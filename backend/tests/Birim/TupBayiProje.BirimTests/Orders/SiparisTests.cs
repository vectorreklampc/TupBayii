using TupBayiProje.Moduller.Orders.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Orders;

// TBP-131 / SOT-ORD-002: siparis aggregate'i — kapali durum makinesi,
// kalem/toplam kurallari ve zorunlu alan dogrulamalari.
public sealed class SiparisTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static Siparis YeniSiparis(string? not = null) =>
        Siparis.Olustur(
            Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
            Guid.CreateVersion7(), "ORD-2026-000001", not, "key-1", "ozet-1", Simdi);

    [Fact]
    public void Olustur_GecerliGirdiler_OlusturulduDurumundaDogar()
    {
        var siparis = YeniSiparis();

        Assert.Equal(SiparisDurumu.Olusturuldu, siparis.Durum);
        Assert.Equal("ORD-2026-000001", siparis.BelgeNo);
        Assert.Equal(Simdi.ToUniversalTime(), siparis.OlusturmaZamani);
        Assert.Equal(Simdi.ToUniversalTime(), siparis.GuncellemeZamani);
        Assert.Null(siparis.KapanisZamani);
        Assert.Empty(siparis.Kalemler);
        Assert.Equal(0m, siparis.TahminiToplam);
    }

    [Fact]
    public void Olustur_BosMusteriId_Reddedilir()
    {
        var hata = Assert.Throws<ArgumentException>(() =>
            Siparis.Olustur(
                Guid.CreateVersion7(), Guid.Empty, Guid.CreateVersion7(),
                Guid.CreateVersion7(), "ORD-2026-000001", null, "k", "o", Simdi));
        Assert.Contains("Musteri", hata.Message);
    }

    [Fact]
    public void Olustur_BosBelgeNo_Reddedilir() =>
        Assert.Throws<ArgumentException>(() => YeniSiparis() is { } &&
            Siparis.Olustur(
                Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(),
                Guid.CreateVersion7(), "", null, "k", "o", Simdi) != null);

    [Fact]
    public void KalemEkle_Olusturuldu_SiraVeTutarYazilir()
    {
        var siparis = YeniSiparis();
        var urunId = Guid.CreateVersion7();
        var tupTuruId = Guid.CreateVersion7();
        var kaynakId = Guid.CreateVersion7();

        var kalem = siparis.KalemEkle(
            urunId, tupTuruId, 2, 500m, SiparisFiyatKaynakTuru.Liste, kaynakId);
        var kalem2 = siparis.KalemEkle(
            urunId, tupTuruId, 1, 300m, SiparisFiyatKaynakTuru.MusteriOzel, kaynakId);

        Assert.Equal(1, kalem.Sira);
        Assert.Equal(2, kalem2.Sira);
        Assert.Equal(1000m, kalem.Tutar);
        Assert.Equal(300m, kalem2.Tutar);
        Assert.Equal(2, siparis.Kalemler.Count);
    }

    [Fact]
    public void KalemEkle_SifirMiktar_Reddedilir()
    {
        var siparis = YeniSiparis();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            siparis.KalemEkle(
                Guid.CreateVersion7(), Guid.CreateVersion7(), 0, 500m,
                SiparisFiyatKaynakTuru.Liste, Guid.CreateVersion7()));
    }

    [Fact]
    public void ToplamiYenidenHesapla_KalemToplaminiYazar()
    {
        var siparis = YeniSiparis();
        var kaynakId = Guid.CreateVersion7();
        siparis.KalemEkle(Guid.CreateVersion7(), Guid.CreateVersion7(), 2, 500m,
            SiparisFiyatKaynakTuru.Liste, kaynakId);
        siparis.KalemEkle(Guid.CreateVersion7(), Guid.CreateVersion7(), 3, 100m,
            SiparisFiyatKaynakTuru.Liste, kaynakId);

        siparis.ToplamiYenidenHesapla();

        Assert.Equal(1300m, siparis.TahminiToplam);
    }

    [Theory]
    [InlineData(SiparisDurumu.Atandi)]
    [InlineData(SiparisDurumu.Iptal)]
    public void DurumDegistir_OlusturuldudanGecerliHedefler_KabulEdilir(SiparisDurumu hedef)
    {
        var siparis = YeniSiparis();
        var simdi = Simdi.AddMinutes(5);

        siparis.DurumDegistir(hedef, simdi);

        Assert.Equal(hedef, siparis.Durum);
        Assert.Equal(simdi.ToUniversalTime(), siparis.GuncellemeZamani);
        Assert.Equal(
            hedef == SiparisDurumu.Iptal ? simdi.ToUniversalTime() : (DateTimeOffset?)null,
            siparis.KapanisZamani);
    }

    [Theory]
    [InlineData(SiparisDurumu.Yolda)]
    [InlineData(SiparisDurumu.TeslimEdildi)]
    [InlineData(SiparisDurumu.Basarisiz)]
    public void DurumDegistir_OlusturuldudanAtlamaliGecis_Reddedilir(SiparisDurumu hedef)
    {
        var siparis = YeniSiparis();

        var hata = Assert.Throws<InvalidOperationException>(() =>
            siparis.DurumDegistir(hedef, Simdi.AddMinutes(5)));

        Assert.Contains("SIPARIS_DURUM_GECIS", hata.Message);
        Assert.Equal(SiparisDurumu.Olusturuldu, siparis.Durum);
    }

    [Fact]
    public void DurumDegistir_TerminaldenCikis_Reddedilir()
    {
        var siparis = YeniSiparis();
        siparis.DurumDegistir(SiparisDurumu.Iptal, Simdi.AddMinutes(5));

        var hata = Assert.Throws<InvalidOperationException>(() =>
            siparis.DurumDegistir(SiparisDurumu.Atandi, Simdi.AddMinutes(10)));

        Assert.Contains("SIPARIS_DURUM_GECIS", hata.Message);
    }

    [Fact]
    public void DurumDegistir_GeriTarih_StateMutasyonsuzReddedilir()
    {
        // ck_siparis_zamanlar'dan once domain reddetmeli — bellek ici
        // state veritabani invariant'iyla celisemez (codex P2).
        var siparis = YeniSiparis();

        var hata = Assert.Throws<ArgumentOutOfRangeException>(() =>
            siparis.DurumDegistir(SiparisDurumu.Atandi, Simdi.AddMinutes(-1)));

        Assert.Contains("SIPARIS_ZAMAN", hata.Message);
        Assert.Equal(SiparisDurumu.Olusturuldu, siparis.Durum);
        Assert.Equal(Simdi.ToUniversalTime(), siparis.GuncellemeZamani);
        Assert.Null(siparis.KapanisZamani);
    }

    [Fact]
    public void DurumDegistir_TamZincir_YolBoyuncaGecerli()
    {
        var siparis = YeniSiparis();

        siparis.DurumDegistir(SiparisDurumu.Atandi, Simdi.AddMinutes(1));
        siparis.DurumDegistir(SiparisDurumu.Yolda, Simdi.AddMinutes(2));
        siparis.DurumDegistir(SiparisDurumu.TeslimEdildi, Simdi.AddMinutes(3));

        Assert.Equal(SiparisDurumu.TeslimEdildi, siparis.Durum);
        Assert.NotNull(siparis.KapanisZamani);
    }
}
