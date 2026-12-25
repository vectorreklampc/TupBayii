using System.Data.Common;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Altyapi;

namespace TupBayiProje.Api;

// Tenant oturumuyla calisan uc'larin ortak istek/baglanti yardimcilari
// (TBP-102 MusteriCariUclari + TBP-126 SatisUclari).
internal static partial class TenantUcYardimcilari
{
    internal const int IdempotencyAnahtariAzamiUzunlugu = 64;
    internal const string TekParaBirimi = "TRY";

    // contracts/openapi.json ParaTutari.tutar deseni. .NET'te '$' sondaki
    // satir sonundan once de eslestigi icin '\z' kullanilir.
    private static readonly Regex ParaBicimi = new(
        @"^-?(0|[1-9][0-9]*)\.[0-9]{2}\z", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Tutar sutunlari numeric(19,4): en fazla 15 tam hane. Sozlesme bu
    // siniri yazmaz; asan tutar veritabanina inmeden 400 alir.
    private const decimal TutarUstSiniri = 1_000_000_000_000_000m;

    // Zorunlu, null olmayan, tekrarsiz alanlar; bilinmeyen alan 400.
    internal static readonly JsonSerializerOptions IstekSecenekleri = new(JsonSerializerDefaults.Web)
    {
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    // Oturum token'indan gelen dogrulanmis baglamla tenant veritabanina baglanir;
    // kiralama ve baglanti request sonunda birlikte iade edilir.
    internal static async Task<TenantKaynak> TenantBaglantiAcAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        TenantBaglantiCozucusu cozucu,
        CancellationToken iptal)
    {
        var kiralama = await cozucu.CozAsync(tenantBaglami, iptal);
        try
        {
            var baglanti = await kiralama.OpenConnectionAsync(iptal);
            return new TenantKaynak(kiralama, baglanti);
        }
        catch
        {
            await kiralama.DisposeAsync();
            throw;
        }
    }

    internal static TenantOperationsTenantVeritabaniBaglami OpsBaglami(
        NpgsqlConnection baglanti, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti).Options, tenantBaglami);

    // Tek-isletmeli tenant modeli: uc'larda isletme kapsami cozumu.
    internal static async Task<Guid> IsletmeIdAsync(
        TenantOperationsTenantVeritabaniBaglami opsDb, CancellationToken iptal) =>
        await opsDb.Isletmeler.Select(i => i.Id).SingleAsync(iptal);

    internal static async Task<byte[]?> IstekGovdesiOkuAsync(HttpContext baglam, int azamiGovdeBayti)
    {
        if (!baglam.Request.HasJsonContentType() || baglam.Request.ContentLength > azamiGovdeBayti)
        {
            return null;
        }

        var tampon = new byte[azamiGovdeBayti + 1];
        var okunan = await baglam.Request.Body.ReadAtLeastAsync(
            tampon, tampon.Length, throwOnEndOfStream: false, baglam.RequestAborted);
        return okunan > azamiGovdeBayti ? null : tampon.AsSpan(0, okunan).ToArray();
    }

    internal static bool GovdeyiCoz<T>(byte[] govde, out T istek) where T : class
    {
        try
        {
            istek = JsonSerializer.Deserialize<T>(govde, IstekSecenekleri)!;
            return istek is not null;
        }
        catch (JsonException)
        {
            istek = null!;
            return false;
        }
        catch (NotSupportedException)
        {
            istek = null!;
            return false;
        }
    }

    internal static bool IdempotencyAnahtariOku(HttpContext baglam, out string anahtar)
    {
        anahtar = baglam.Request.Headers["Idempotency-Key"].ToString().Trim();
        return anahtar.Length is >= 1 and <= IdempotencyAnahtariAzamiUzunlugu;
    }

    internal static bool TekilIhlaliMi(DbUpdateException ex, string kisitAdi) =>
        ex.InnerException is PostgresException pg &&
        pg.SqlState == PostgresErrorCodes.UniqueViolation &&
        pg.ConstraintName == kisitAdi;

    // Tek tek sinir icindeki tutarlarin carpimi veya birikimli toplami
    // (satir tutari, genel toplam, rapor projection'i) yine sutuna
    // sigmayabilir. Yalniz tutar kabul eden yazma uclari istemci hatasi
    // sayar; baska yerde 22003 ic hatadir.
    internal static bool SayisalSinirAsimiMi(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.NumericValueOutOfRange };

    // Dolmus bir birikimli toplam sonraki gecerli istekleri de reddettirir;
    // 400 bunu operasyondan gizlemesin diye tenant'i gosteren bir uyari
    // yazilir. Tutar ve musteri kimligi loglanmaz.
    internal static IResult SayisalSinirYaniti(HttpContext baglam)
    {
        var log = baglam.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger(typeof(TenantUcYardimcilari));
        SayisalSinirAsildi(
            log, baglam.GetEndpoint()?.DisplayName,
            OturumKimlikDogrulamaIsleyicisi.TenantBaglami(baglam).TenantId, baglam.TraceIdentifier);
        return HataYaniti.Dogrulama(baglam);
    }

    [LoggerMessage(
        Level = LogLevel.Warning, Message = "Tutar veri sinirini asti: {Uc} {TenantId} {TraceId}")]
    private static partial void SayisalSinirAsildi(
        ILogger log, string? uc, Guid tenantId, string traceId);

    // Rapor aralik parametresi; sozlesmedeki "date" bicimi disindaki
    // (kulture bagli) yazimlar reddedilir.
    internal static bool GunCoz(string? metin, out DateOnly gun) => DateOnly.TryParseExact(
        metin, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out gun);

    internal static object Sayfalama(int page, int pageSize, int toplam) => new
    {
        page,
        pageSize,
        totalItems = toplam,
        totalPages = (toplam + pageSize - 1) / pageSize,
    };

    internal static object ParaYanit(decimal tutar) => new
    {
        tutar = tutar.ToString("0.00", CultureInfo.InvariantCulture),
        paraBirimi = TekParaBirimi,
    };

    internal static bool ParaCoz(ParaTutari? para, out decimal tutar)
    {
        tutar = 0;
        return para is { paraBirimi: TekParaBirimi, tutar: { } metin } &&
            ParaBicimi.IsMatch(metin) &&
            decimal.TryParse(metin, NumberStyles.Number, CultureInfo.InvariantCulture, out tutar) &&
            Math.Abs(tutar) < TutarUstSiniri;
    }

    internal static decimal ParaDeger(ParaTutari para) =>
        decimal.Parse(para.tutar!, NumberStyles.Number, CultureInfo.InvariantCulture);

    internal sealed class TenantKaynak(
        TenantVeritabaniDataSourceKiralama kiralama, NpgsqlConnection baglanti) : IAsyncDisposable
    {
        public NpgsqlConnection Baglanti { get; } = baglanti;

        public async ValueTask DisposeAsync()
        {
            await Baglanti.DisposeAsync();
            await kiralama.DisposeAsync();
        }
    }

    // Contract'taki ParaTutari semasi: {tutar: "123.45" metin, paraBirimi: "TRY"}.
    internal sealed record ParaTutari(string? tutar, string? paraBirimi);
}
