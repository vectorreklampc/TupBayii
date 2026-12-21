using System.Security.Cryptography;
using TupBayiProje.Moduller.Licensing.Altyapi;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// ADR-010 / TBP-172: sunucu tarafi uretim guard'lari ve uretici -> dogrulayici
// uctan uca akisi. Revoke/askida cihaz veya lisans icin artefakt uretilmez.
public sealed class OfflineLisansUreticiTests : IDisposable
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private readonly OfflineLisansUretici uretici =
        new("k1", ECDsa.Create(ECCurve.NamedCurves.nistP256));

    public void Dispose() => uretici.Dispose();

    private static (Lisans Lisans, Cihaz Cihaz) AktifCift()
    {
        var abonelik = Abonelik.Baslat(Guid.CreateVersion7(), 14, 30, 7, 3, Simdi);
        var lisans = Lisans.Olustur(abonelik, Simdi);
        lisans.Aktiflestir(Simdi);
        var cihaz = Cihaz.Kaydet(lisans, "Tezgah-1", Simdi);
        cihaz.Aktiflestir(Simdi);
        return (lisans, cihaz);
    }

    private Dictionary<string, byte[]> Anahtarlar() => new() { ["k1"] = uretici.HerkeseAcikAnahtar() };

    [Fact]
    public void AktifLisansVeCihaz_UretilenArtefaktDogrulanir()
    {
        var (lisans, cihaz) = AktifCift();

        var token = uretici.Uret(lisans, cihaz, Simdi);

        Assert.Equal(
            OfflineLisansDogrulamaSonucu.Gecerli,
            OfflineLisansDogrulayici.Dogrula(token, Anahtarlar(), cihaz.Id, lisans.TenantId, Simdi.AddDays(1), null).Sonuc);
        Assert.Equal(
            OfflineLisansDogrulamaSonucu.SureDoldu,
            OfflineLisansDogrulayici.Dogrula(token, Anahtarlar(), cihaz.Id, lisans.TenantId, Simdi.AddDays(7), null).Sonuc);
    }

    [Fact]
    public void BaskaBirCihazaAitArtefakt_CihazUyumsuz()
    {
        var (lisans, cihaz) = AktifCift();
        var token = uretici.Uret(lisans, cihaz, Simdi);

        Assert.Equal(
            OfflineLisansDogrulamaSonucu.CihazUyumsuz,
            OfflineLisansDogrulayici.Dogrula(token, Anahtarlar(), Guid.CreateVersion7(), lisans.TenantId, Simdi, null).Sonuc);
    }

    [Fact]
    public void GeriAlinmisCihaz_ArtefaktUretilmez()
    {
        var (lisans, cihaz) = AktifCift();
        cihaz.GeriAl(Simdi);

        var hata = Assert.Throws<InvalidOperationException>(() => uretici.Uret(lisans, cihaz, Simdi));
        Assert.StartsWith(OfflineLisansUretici.HataKoduUretimGecersiz, hata.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AskidaCihaz_ArtefaktUretilmez()
    {
        var (lisans, cihaz) = AktifCift();
        cihaz.AskiyaAl(Simdi);

        Assert.Throws<InvalidOperationException>(() => uretici.Uret(lisans, cihaz, Simdi));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AskidaVeyaGeriAlinmisLisans_ArtefaktUretilmez(bool geriAl)
    {
        var (lisans, cihaz) = AktifCift();
        if (geriAl)
        {
            lisans.GeriAl(Simdi);
        }
        else
        {
            lisans.AskiyaAl(Simdi);
        }

        Assert.Throws<InvalidOperationException>(() => uretici.Uret(lisans, cihaz, Simdi));
    }

    [Fact]
    public void BaskaLisansinCihazi_ArtefaktUretilmez()
    {
        var (lisans, _) = AktifCift();
        var (_, baskaCihaz) = AktifCift();

        Assert.Throws<InvalidOperationException>(() => uretici.Uret(lisans, baskaCihaz, Simdi));
    }

    [Fact]
    public void BaskaBir256BitEgri_ConstructorReddeder()
    {
        using var brainpool = ECDsa.Create(ECCurve.NamedCurves.brainpoolP256r1);

        Assert.Throws<ArgumentException>(() => new OfflineLisansUretici("k1", brainpool));
    }

    [Fact]
    public void P256DisiAnahtar_ConstructorReddeder()
    {
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);

        Assert.Throws<ArgumentException>(() => new OfflineLisansUretici("k1", p384));
    }
}
