using System.Buffers.Text;
using System.Security.Cryptography;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Licensing;

// ADR-010 / TBP-172: imza, anahtar rotasyonu, cihaz baglami, sure ve clock-tamper
// negatif testleri. Dogrulayici fail-closed'dur; her ret kararli sonuc uretir.
public sealed class OfflineLisansDogrulayiciTests : IDisposable
{
    private static readonly DateTimeOffset Duzenleme = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid LisansId = Guid.CreateVersion7();
    private static readonly Guid CihazId = Guid.CreateVersion7();
    private static readonly Guid TenantId = Guid.CreateVersion7();

    private readonly ECDsa anahtarA = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly ECDsa anahtarB = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose()
    {
        anahtarA.Dispose();
        anahtarB.Dispose();
    }

    private static string Imzala(ECDsa anahtar, string kid, Guid? cihazId = null, Guid? tenantId = null)
    {
        var artefakt = OfflineLisansArtefakti.Olustur(kid, LisansId, cihazId ?? CihazId, tenantId ?? TenantId, Duzenleme);
        var imza = anahtar.SignData(
            artefakt.KanonikBayt(), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return OfflineLisansDogrulayici.Birlestir(artefakt, imza);
    }

    private Dictionary<string, byte[]> Anahtarlar() => new()
    {
        ["k1"] = anahtarA.ExportSubjectPublicKeyInfo(),
    };

    private static OfflineLisansKarari Karar(
        string? token, Dictionary<string, byte[]> anahtarlar, DateTimeOffset simdi, DateTimeOffset? sonGorulen = null) =>
        OfflineLisansDogrulayici.Dogrula(token, anahtarlar, CihazId, TenantId, simdi, sonGorulen);

    private static OfflineLisansDogrulamaSonucu Dogrula(
        string? token, Dictionary<string, byte[]> anahtarlar, DateTimeOffset simdi, DateTimeOffset? sonGorulen = null) =>
        Karar(token, anahtarlar, simdi, sonGorulen).Sonuc;

    // Olustur'u atlayarak bagimsiz hazirlanmis kanonik bayt: dogrulayici uretici davranisina guvenmemeli.
    private static string HamImzala(ECDsa anahtar, long duzenleme, long bitis)
    {
        var kanonik = System.Text.Encoding.ASCII.GetBytes(
            $"v1|k1|{LisansId:N}|{CihazId:N}|{TenantId:N}|{duzenleme}|{bitis}");
        var imza = anahtar.SignData(
            kanonik, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        return $"{Base64Url.EncodeToString(kanonik)}.{Base64Url.EncodeToString(imza)}";
    }

    [Fact]
    public void GecerliArtefakt_SureIcindeGecerli()
    {
        var token = Imzala(anahtarA, "k1");

        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(token, Anahtarlar(), Duzenleme.AddDays(3)));
        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(token, Anahtarlar(), Duzenleme.AddDays(7).AddSeconds(-1)));
    }

    [Fact]
    public void SureSiniri_YedinciGunBitisindeDolar()
    {
        var token = Imzala(anahtarA, "k1");

        Assert.Equal(OfflineLisansDogrulamaSonucu.SureDoldu, Dogrula(token, Anahtarlar(), Duzenleme.AddDays(7)));
        Assert.Equal(OfflineLisansDogrulamaSonucu.SureDoldu, Dogrula(token, Anahtarlar(), Duzenleme.AddDays(30)));
    }

    [Fact]
    public void YanlisAnahtarIleImzali_ImzaGecersiz()
    {
        var token = Imzala(anahtarB, "k1");

        Assert.Equal(OfflineLisansDogrulamaSonucu.ImzaGecersiz, Dogrula(token, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void IcerikDegistirilirse_ImzaGecersiz()
    {
        var token = Imzala(anahtarA, "k1");
        var parcalar = token.Split('.');
        var kanonik = Base64Url.DecodeFromChars(parcalar[0]);
        // lisansId'nin ilk hex karakterini degistir: bicim gecerli kalir, yalniz imza bozulur.
        kanonik[6] = (byte)(kanonik[6] == (byte)'a' ? 'b' : 'a');
        var kurcalanmis = $"{Base64Url.EncodeToString(kanonik)}.{parcalar[1]}";

        Assert.Equal(OfflineLisansDogrulamaSonucu.ImzaGecersiz, Dogrula(kurcalanmis, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void BozukImzaBayti_ImzaGecersiz()
    {
        var token = Imzala(anahtarA, "k1");
        var parcalar = token.Split('.');
        var imza = Base64Url.DecodeFromChars(parcalar[1]);
        imza[0] ^= 0xFF;
        var kurcalanmis = $"{parcalar[0]}.{Base64Url.EncodeToString(imza)}";

        Assert.Equal(OfflineLisansDogrulamaSonucu.ImzaGecersiz, Dogrula(kurcalanmis, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tek-parca")]
    [InlineData("a.b.c")]
    [InlineData("###.###")]
    public void BozukBicim_BicimGecersiz(string? token)
    {
        Assert.Equal(OfflineLisansDogrulamaSonucu.BicimGecersiz, Dogrula(token, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void AsiriUzunToken_BicimGecersiz()
    {
        Assert.Equal(
            OfflineLisansDogrulamaSonucu.BicimGecersiz,
            Dogrula(new string('A', 2000) + ".AAAA", Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void AnahtarRotasyonu_EskiKidAktifKaldigiSurecDogrulanirCikarilincaRet()
    {
        var eskiToken = Imzala(anahtarA, "k1");
        var yeniToken = Imzala(anahtarB, "k2");
        var iki = new Dictionary<string, byte[]>
        {
            ["k1"] = anahtarA.ExportSubjectPublicKeyInfo(),
            ["k2"] = anahtarB.ExportSubjectPublicKeyInfo(),
        };
        var yalnizYeni = new Dictionary<string, byte[]> { ["k2"] = anahtarB.ExportSubjectPublicKeyInfo() };
        var simdi = Duzenleme.AddHours(1);

        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(eskiToken, iki, simdi));
        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(yeniToken, iki, simdi));
        Assert.Equal(OfflineLisansDogrulamaSonucu.AnahtarBilinmiyor, Dogrula(eskiToken, yalnizYeni, simdi));
    }

    [Fact]
    public void KidSahteleme_YeniKidAltindaEskiAnahtarImzasiReddedilir()
    {
        // k2 adiyla yayimlanmis ama k1 anahtarinin imzasi: kid'e guvenilmez, imza o kid'in anahtariyla dogrulanir.
        var token = Imzala(anahtarA, "k2");
        var anahtarlar = new Dictionary<string, byte[]>
        {
            ["k1"] = anahtarA.ExportSubjectPublicKeyInfo(),
            ["k2"] = anahtarB.ExportSubjectPublicKeyInfo(),
        };

        Assert.Equal(OfflineLisansDogrulamaSonucu.ImzaGecersiz, Dogrula(token, anahtarlar, Duzenleme.AddHours(1)));
    }

    [Fact]
    public void BaskaCihazVeyaBaskaTenant_CihazUyumsuz()
    {
        var baskaCihaz = Imzala(anahtarA, "k1", cihazId: Guid.CreateVersion7());
        var baskaTenant = Imzala(anahtarA, "k1", tenantId: Guid.CreateVersion7());
        var simdi = Duzenleme.AddHours(1);

        Assert.Equal(OfflineLisansDogrulamaSonucu.CihazUyumsuz, Dogrula(baskaCihaz, Anahtarlar(), simdi));
        Assert.Equal(OfflineLisansDogrulamaSonucu.CihazUyumsuz, Dogrula(baskaTenant, Anahtarlar(), simdi));
    }

    [Fact]
    public void SaatDuzenlemedenOnceyeAlinirsa_SaatGeriAlindi()
    {
        var token = Imzala(anahtarA, "k1");

        Assert.Equal(OfflineLisansDogrulamaSonucu.SaatGeriAlindi, Dogrula(token, Anahtarlar(), Duzenleme.AddMinutes(-6)));
        // 5 dk tolerans icinde kalan kayma kabul edilir.
        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(token, Anahtarlar(), Duzenleme.AddMinutes(-4)));
    }

    [Fact]
    public void SaatSonGorulendenGeriAlinirsa_SaatGeriAlindi_SureDolmusOlsaDaGeriAlmaOncelikli()
    {
        var token = Imzala(anahtarA, "k1");
        var sonGorulen = Duzenleme.AddDays(6);

        Assert.Equal(
            OfflineLisansDogrulamaSonucu.SaatGeriAlindi,
            Dogrula(token, Anahtarlar(), Duzenleme.AddDays(2), sonGorulen));
        Assert.Equal(
            OfflineLisansDogrulamaSonucu.Gecerli,
            Dogrula(token, Anahtarlar(), sonGorulen.AddMinutes(-4), sonGorulen));
    }

    [Fact]
    public void SaatiGeriAlipSureyiUzatmaSaldirisi_Reddedilir()
    {
        // Cihaz 8. gunde sureyi dolmus gormus (sonGorulen); saati 2. gune alarak artefakti yeniden aktiflemeye calisir.
        var token = Imzala(anahtarA, "k1");
        var sonGorulen = Duzenleme.AddDays(8);

        Assert.NotEqual(
            OfflineLisansDogrulamaSonucu.Gecerli,
            Dogrula(token, Anahtarlar(), Duzenleme.AddDays(2), sonGorulen));
    }

    [Fact]
    public void SureDolduktanSonraSaatGeriAlma_SonGorulenIlerlediginiGarantiler()
    {
        var token = Imzala(anahtarA, "k1");

        // 6. gun gecerli; 8. gun SureDoldu ama sonGorulen yine de 8. gune ilerler.
        var gun6 = Karar(token, Anahtarlar(), Duzenleme.AddDays(6), null);
        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, gun6.Sonuc);
        var gun8 = Karar(token, Anahtarlar(), Duzenleme.AddDays(8), gun6.SonGorulen);
        Assert.Equal(OfflineLisansDogrulamaSonucu.SureDoldu, gun8.Sonuc);
        Assert.Equal(Duzenleme.AddDays(8), gun8.SonGorulen);

        // Saat 6. gune geri alinirsa kalici sonGorulen ile ret edilir.
        var geri = Karar(token, Anahtarlar(), Duzenleme.AddDays(6), gun8.SonGorulen);
        Assert.Equal(OfflineLisansDogrulamaSonucu.SaatGeriAlindi, geri.Sonuc);
        Assert.Equal(Duzenleme.AddDays(8), geri.SonGorulen);
    }

    [Fact]
    public void SureBitisindeSaatToleransIcindeGeriAlinirsa_SureDolduKalir()
    {
        var token = Imzala(anahtarA, "k1");
        var bitis = Duzenleme.AddDays(7);

        var dolmus = Karar(token, Anahtarlar(), bitis, null);
        Assert.Equal(OfflineLisansDogrulamaSonucu.SureDoldu, dolmus.Sonuc);

        var geri = Karar(token, Anahtarlar(), bitis.AddMinutes(-4), dolmus.SonGorulen);
        Assert.Equal(OfflineLisansDogrulamaSonucu.SureDoldu, geri.Sonuc);

        // Saat hic ilerlememis cihazda toleransin icindeki geri kayma yine de gecerli sayilir (sonGorulen yok).
        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Karar(token, Anahtarlar(), bitis.AddMinutes(-4), null).Sonuc);
    }

    [Fact]
    public void SonGorulen_YalnizImzasiDogrulanmisKontrolIleIlerler()
    {
        var onceki = Duzenleme;
        var gelecek = Duzenleme.AddDays(365);
        var bozuk = Karar("###.###", Anahtarlar(), gelecek, onceki);
        var yanlisImza = Karar(Imzala(anahtarB, "k1"), Anahtarlar(), gelecek, onceki);
        var baskaCihaz = Karar(Imzala(anahtarA, "k1", cihazId: Guid.CreateVersion7()), Anahtarlar(), gelecek, onceki);

        Assert.Equal(onceki, bozuk.SonGorulen);
        Assert.Equal(onceki, yanlisImza.SonGorulen);
        Assert.Equal(onceki, baskaCihaz.SonGorulen);
    }

    [Fact]
    public void SonGorulen_Monotondur_GeriGidenSaatOncekiDegeriDusurmez()
    {
        var token = Imzala(anahtarA, "k1");
        var onceki = Duzenleme.AddHours(2);

        var karar = Karar(token, Anahtarlar(), Duzenleme.AddHours(2).AddMinutes(-3), onceki);

        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, karar.Sonuc);
        Assert.Equal(onceki, karar.SonGorulen);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(8)]
    [InlineData(6)]
    public void SurePenceresiYediGunDegilse_ImzaGecerliOlsaBicimGecersiz(int gun)
    {
        var token = HamImzala(anahtarA, Duzenleme.ToUnixTimeSeconds(), Duzenleme.AddDays(gun).ToUnixTimeSeconds());

        Assert.Equal(OfflineLisansDogrulamaSonucu.BicimGecersiz, Dogrula(token, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void HamImzaliYediGunlukArtefakt_Gecerli()
    {
        var token = HamImzala(anahtarA, Duzenleme.ToUnixTimeSeconds(), Duzenleme.AddDays(7).ToUnixTimeSeconds());

        Assert.Equal(OfflineLisansDogrulamaSonucu.Gecerli, Dogrula(token, Anahtarlar(), Duzenleme.AddHours(1)));
    }

    [Fact]
    public void KatalogdaP256DisiAnahtar_ImzaGecerliGorunseBileRet()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var kanonik = OfflineLisansArtefakti.Olustur("k1", LisansId, CihazId, TenantId, Duzenleme).KanonikBayt();
        var imza = p384.SignData(kanonik, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var token = $"{Base64Url.EncodeToString(kanonik)}.{Base64Url.EncodeToString(imza)}";
        var katalog = new Dictionary<string, byte[]> { ["k1"] = p384.ExportSubjectPublicKeyInfo() };

        Assert.Equal(OfflineLisansDogrulamaSonucu.ImzaGecersiz, Dogrula(token, katalog, Duzenleme.AddHours(1)));
    }

    [Fact]
    public void Dogrula_NullAnahtarKumesi_Atar()
    {
        Assert.Throws<ArgumentNullException>(() =>
            OfflineLisansDogrulayici.Dogrula("a.b", null!, CihazId, TenantId, Duzenleme, null));
    }

    [Theory]
    [InlineData("")]
    [InlineData("k|1")]
    [InlineData("k 1")]
    [InlineData("k-123456789012345678901234567890123")]
    public void Olustur_GecersizKid_Atar(string kid)
    {
        Assert.Throws<ArgumentException>(() =>
            OfflineLisansArtefakti.Olustur(kid, LisansId, CihazId, TenantId, Duzenleme));
    }
}
