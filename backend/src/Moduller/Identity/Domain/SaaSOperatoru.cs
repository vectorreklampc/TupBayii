namespace TupBayiProje.Moduller.Identity.Domain;

// SOT-IDN-001 (2026-12-11 insan karari): SaaS operatoru control-plane kimligidir; tenant baglanti
// alani yoktur — operator token'i tenant baglami uretemez. Kullanici ile ayni parola ve kilit
// kurallari uygulanir; pasifleştirme oturumlarin hepsini kapatir (DogrulaAsync pasifi redder).
public sealed class SaaSOperatoru
{
    public const int KullaniciAdiAzamiUzunlugu = 64;
    public const int AzamiBasarisizGiris = Kullanici.AzamiBasarisizGiris;
    public static readonly TimeSpan GirisKilidiSuresi = Kullanici.GirisKilidiSuresi;

    private SaaSOperatoru(Guid id, string kullaniciAdi, string parolaOzeti)
    {
        Id = id;
        KullaniciAdi = kullaniciAdi;
        ParolaOzeti = parolaOzeti;
    }

    public Guid Id { get; private set; }

    public string KullaniciAdi { get; private set; }

    public string ParolaOzeti { get; private set; }

    public int BasarisizGirisSayisi { get; private set; }

    public DateTimeOffset? GirisKilidiBitisZamani { get; private set; }

    public DateTimeOffset? PasiflestirmeZamani { get; private set; }

    public static SaaSOperatoru Olustur(string kullaniciAdi, string parola)
    {
        var normal = Kullanici.KullaniciAdiNormallestir(kullaniciAdi);
        return new(Guid.CreateVersion7(), normal, ParolaOzetleyici.Ozetle(parola));
    }

    public bool ParolaDogrula(string parola) => ParolaOzetleyici.Dogrula(parola, ParolaOzeti);

    public void ParolaDegistir(string yeniParola)
    {
        ParolaOzeti = ParolaOzetleyici.Ozetle(yeniParola);
        BasarisizGirisSayisi = 0;
        GirisKilidiBitisZamani = null;
    }

    // Idempotent: ilk pasif zamani korunur.
    public void Pasiflestir(DateTimeOffset simdi) => PasiflestirmeZamani ??= simdi.ToUniversalTime();
}
