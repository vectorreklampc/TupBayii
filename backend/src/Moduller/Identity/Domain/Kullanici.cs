using System.Text.RegularExpressions;

namespace TupBayiProje.Moduller.Identity.Domain;

// SOT-IDN-001: kullanici kimligi, parola ozeti ve R0.1 pilot tenant bagi (TBP-249 yorum 11167).
// Tenant bagi yalniz bu kayittan sunucuda cozulur; kullanici adi kuresel tekildir ve giris tenant degeri almaz.
public sealed partial class Kullanici
{
    public const int KullaniciAdiAzamiUzunlugu = 64;

    // Brute-force korumasi: kilit penceresinde en fazla bu kadar parola dogrulamasi yapilir.
    public const int AzamiBasarisizGiris = 5;
    public static readonly TimeSpan GirisKilidiSuresi = TimeSpan.FromMinutes(15);

    private Kullanici(Guid id, Guid tenantId, string kullaniciAdi, string parolaOzeti)
    {
        Id = id;
        TenantId = tenantId;
        KullaniciAdi = kullaniciAdi;
        ParolaOzeti = parolaOzeti;
    }

    public Guid Id { get; private set; }

    public Guid TenantId { get; private set; }

    public string KullaniciAdi { get; private set; }

    public string ParolaOzeti { get; private set; }

    // Son basarili giristen beri ayrilan deneme hakki; basarili giriste sifirlanir. Sayac ve kilit
    // yarisa dayanikli olmak icin yalniz Identity altyapisinin tek atomik UPDATE'i ile degisir.
    public int BasarisizGirisSayisi { get; private set; }

    public DateTimeOffset? GirisKilidiBitisZamani { get; private set; }

    // TBP-79: kullanici pasifleştirilince acik tum oturumlari dogrulamada reddedilir; ilk zaman korunur.
    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static Kullanici Olustur(Guid tenantId, string kullaniciAdi, string parola)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("Tenant kimligi bos olamaz.", nameof(tenantId));
        }

        return new(Guid.CreateVersion7(), tenantId, KullaniciAdiNormallestir(kullaniciAdi), ParolaOzetleyici.Ozetle(parola));
    }

    public static string KullaniciAdiNormallestir(string kullaniciAdi)
    {
        ArgumentNullException.ThrowIfNull(kullaniciAdi);

        var normal = kullaniciAdi.Trim().ToLowerInvariant();
        if (!KullaniciAdiDeseni().IsMatch(normal))
        {
            throw new ArgumentException("Kullanici adi 3-64 karakter a-z, 0-9, '.', '_' veya '-' olmalidir.", nameof(kullaniciAdi));
        }

        return normal;
    }

    public bool ParolaDogrula(string parola) => ParolaOzetleyici.Dogrula(parola, ParolaOzeti);

    // Yeni ozet yazilirken kilit/sayac da sifirlanir: degisiklik hesap ele gecirme suphesiyle kilitli
    // hesabi kurtarmanin da yolu oldugundan kilit degisiklikle birlikte tek adimda kalkar.
    public void ParolaDegistir(string yeniParola)
    {
        ParolaOzeti = ParolaOzetleyici.Ozetle(yeniParola);
        BasarisizGirisSayisi = 0;
        GirisKilidiBitisZamani = null;
    }

    // Idempotent: ilk pasif zamani korunur.
    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();

    // DB check constraint ck_kullanici_kullanici_adi ayni deseni uygular.
    [GeneratedRegex("^[a-z0-9._-]{3,64}$", RegexOptions.CultureInvariant)]
    private static partial Regex KullaniciAdiDeseni();
}
