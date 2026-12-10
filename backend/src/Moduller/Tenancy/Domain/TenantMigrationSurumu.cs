using System.Text.RegularExpressions;

namespace TupBayiProje.Moduller.Tenancy.Domain;

// TBP-66 / ADR-016 / SOT-TEN-001: her tenant'in fiziksel veritabanina uygulanmis son
// migration kimliginin Master DB kaydi. Tek yazma yetkisi Tenancy'dedir; kayit is
// orkestrasyonu (TBP-67/68) tarafindan basari kanitiyla ilerletilir. Geriye surum
// yazimi yasaktir — downgrade destructive karar ve insan kapisina aittir.
public sealed class TenantMigrationSurumu
{
    public const string HataKoduSurumGecersiz = "MIG_SURUM_GECERSIZ";
    public const string HataKoduSurumGeri = "MIG_SURUM_GERI";

    // surum_id kolon siniri (varchar(128)). Kimlikler kanonik EF migration biçimindedir
    // (yyyyMMddHHmmss_Ad); sabit genislikli zaman damgasi on eki ordinal karsilastirmayi
    // monoton ilerleme ile esdeger kilar — bicim disi kimlik dogrulamada reddedilir.
    public const int MaxSurumIdUzunlugu = 128;

    private static readonly Regex SurumIdKalibi = new(@"^\d{14}_[A-Za-z][A-Za-z0-9_]*$", RegexOptions.Compiled);

    private TenantMigrationSurumu(Guid id, Guid tenantId, string surumId, DateTimeOffset olusturmaZamani)
    {
        Id = id;
        TenantId = tenantId;
        SurumId = surumId;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string SurumId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static TenantMigrationSurumu Olustur(Guid tenantId, string surumId, DateTimeOffset simdi)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        SurumIdDogrula(surumId);
        return new TenantMigrationSurumu(Guid.CreateVersion7(), tenantId, surumId, simdi.ToUniversalTime());
    }

    // Forward-only: yeni surum mevcuttan ordinal buyuk olmalidir; ayni veya geri surum
    // kararli MIG_SURUM_GERI ile state birakmadan reddedilir.
    public void SurumYukselt(string yeniSurumId, DateTimeOffset simdi)
    {
        SurumIdDogrula(yeniSurumId);
        if (string.CompareOrdinal(yeniSurumId, SurumId) <= 0)
        {
            throw new InvalidOperationException(
                $"{HataKoduSurumGeri}: {yeniSurumId} surumu {SurumId} surumunden ileride degil.");
        }

        SurumId = yeniSurumId;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    private static void SurumIdDogrula(string surumId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(surumId);
        if (surumId.Length > MaxSurumIdUzunlugu || !SurumIdKalibi.IsMatch(surumId))
        {
            throw new ArgumentException(
                $"{HataKoduSurumGecersiz}: surum kimligi yyyyMMddHHmmss_Ad biciminde ve {MaxSurumIdUzunlugu} karakteri asmamali olmalidir.", nameof(surumId));
        }
    }
}
