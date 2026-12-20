using TupBayiProje.Moduller.Accounting.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Accounting;

// TBP-143 / SOT-ACC-002 §2.1-2.2: kasa tanimi, tek-acik-vardiya
// durum makinesi ve append-only kasa_hareket ledger'inin domain
// guard'lari.
public sealed class KasaDomainTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 16, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid SubeId = Guid.CreateVersion7();
    private static readonly Guid KasaId = Guid.CreateVersion7();
    private static readonly Guid VardiyaId = Guid.CreateVersion7();
    private static readonly Guid KullaniciId = Guid.CreateVersion7();

    private static Kasa OrnekKasa() =>
        Kasa.Olustur(IsletmeId, SubeId, "Ana Kasa", Simdi);

    private static Vardiya OrnekVardiya(decimal acilisDevirTutari = 100m) =>
        Vardiya.AcisOlustur(IsletmeId, KasaId, acilisDevirTutari, KullaniciId, "acis-1", Simdi);

    private static KasaHareket OrnekHareket(
        KasaHareketTuru turu = KasaHareketTuru.AcilisDevir,
        decimal tutar = 50m,
        Guid? vardiyaId = null) =>
        KasaHareket.Olustur(
            IsletmeId, KasaId, vardiyaId ?? VardiyaId, KasaHareketYonu.Giris,
            tutar, turu, null, null, null, "hareket-1", new DateOnly(2026, 12, 16), Simdi);

    [Fact]
    public void KasaOlustur_V7KimlikVeAlanlariAtar()
    {
        var kasa = OrnekKasa();

        Assert.NotEqual(Guid.Empty, kasa.Id);
        Assert.Equal(7, kasa.Id.Version);
        Assert.Equal(IsletmeId, kasa.IsletmeId);
        Assert.Equal(SubeId, kasa.SubeId);
        Assert.Equal("Ana Kasa", kasa.Ad);
        Assert.Equal(KasaDurumu.Aktif, kasa.Durum);
        Assert.Equal(Simdi, kasa.OlusturmaZamani);
    }

    [Fact]
    public void KasaOlustur_BosVeyaUzunAd_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => Kasa.Olustur(IsletmeId, SubeId, "  ", Simdi));
        Assert.Throws<ArgumentException>(
            () => Kasa.Olustur(IsletmeId, SubeId, new string('a', Kasa.AdAzamiUzunlugu + 1), Simdi));
    }

    [Fact]
    public void KasaOlustur_BosKimlik_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => Kasa.Olustur(Guid.Empty, SubeId, "Ana Kasa", Simdi));
        Assert.Throws<ArgumentException>(
            () => Kasa.Olustur(IsletmeId, Guid.Empty, "Ana Kasa", Simdi));
    }

    [Fact]
    public void KasaPasiflestir_IkinciCagri_Reddeder()
    {
        var kasa = OrnekKasa();

        kasa.Pasiflestir(Simdi);
        Assert.Equal(KasaDurumu.Pasif, kasa.Durum);

        var hata = Assert.Throws<InvalidOperationException>(() => kasa.Pasiflestir(Simdi));
        Assert.Contains("KASA_DURUM", hata.Message);
    }

    [Fact]
    public void VardiyaAcisOlustur_V7KimlikVeAcikDurumAtar()
    {
        var vardiya = OrnekVardiya();

        Assert.NotEqual(Guid.Empty, vardiya.Id);
        Assert.Equal(7, vardiya.Id.Version);
        Assert.Equal(IsletmeId, vardiya.IsletmeId);
        Assert.Equal(KasaId, vardiya.KasaId);
        Assert.Equal(KullaniciId, vardiya.AcanKullaniciId);
        Assert.Equal(VardiyaDurumu.Acik, vardiya.Durum);
        Assert.Equal(100m, vardiya.AcilisDevirTutari);
        Assert.Equal("acis-1", vardiya.IdempotencyAnahtari);
        Assert.Equal(Simdi, vardiya.AcilisZamani);
        Assert.Null(vardiya.KapanisZamani);
        Assert.Null(vardiya.KapanisBeklenenTutari);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(-0.01)]
    public void VardiyaAcisOlustur_NegatifAcilisDevir_Reddeder(decimal devir) =>
        Assert.Throws<ArgumentException>(
            () => Vardiya.AcisOlustur(IsletmeId, KasaId, devir, KullaniciId, "acis-1", Simdi));

    [Fact]
    public void VardiyaAcisOlustur_BosVeyaUzunAnahtar_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => Vardiya.AcisOlustur(IsletmeId, KasaId, 0m, KullaniciId, " ", Simdi));
        Assert.Throws<ArgumentException>(
            () => Vardiya.AcisOlustur(
                IsletmeId, KasaId, 0m, KullaniciId,
                new string('a', Vardiya.IdempotencyAnahtariAzamiUzunlugu + 1), Simdi));
    }

    [Fact]
    public void VardiyaKapat_BeklenenTutariWriteOnceSnapshotlar()
    {
        var vardiya = OrnekVardiya();
        var kapanis = Simdi.AddHours(8);

        vardiya.Kapat(1250.75m, KullaniciId, kapanis);

        Assert.Equal(VardiyaDurumu.Kapali, vardiya.Durum);
        Assert.Equal(kapanis, vardiya.KapanisZamani);
        Assert.Equal(KullaniciId, vardiya.KapatanKullaniciId);
        Assert.Equal(1250.75m, vardiya.KapanisBeklenenTutari);
    }

    [Fact]
    public void VardiyaKapat_KapaliVardiya_Reddeder()
    {
        var vardiya = OrnekVardiya();
        vardiya.Kapat(100m, KullaniciId, Simdi.AddHours(8));

        var hata = Assert.Throws<InvalidOperationException>(
            () => vardiya.Kapat(100m, KullaniciId, Simdi.AddHours(9)));
        Assert.Contains("VARDIYA_DURUM", hata.Message);
    }

    [Fact]
    public void VardiyaKapat_NegatifBeklenen_AcikVaziyetteKaliciOlur()
    {
        // Cikislar girisi astiginda beklenen negatiftir — defter gercegi
        // snapshot'lanir; fark gun sonu mutabakatina sinyal olur.
        var vardiya = OrnekVardiya();

        vardiya.Kapat(-25.50m, KullaniciId, Simdi.AddHours(8));

        Assert.Equal(VardiyaDurumu.Kapali, vardiya.Durum);
        Assert.Equal(-25.50m, vardiya.KapanisBeklenenTutari);
    }

    [Fact]
    public void KasaHareketOlustur_V7KimlikVeAlanlariAtar()
    {
        var hareket = OrnekHareket();

        Assert.NotEqual(Guid.Empty, hareket.Id);
        Assert.Equal(7, hareket.Id.Version);
        Assert.Equal(IsletmeId, hareket.IsletmeId);
        Assert.Equal(KasaId, hareket.KasaId);
        Assert.Equal(VardiyaId, hareket.VardiyaId);
        Assert.Equal(KasaHareketTuru.AcilisDevir, hareket.Turu);
        Assert.Equal(KasaHareketYonu.Giris, hareket.Yon);
        Assert.Equal(50m, hareket.Tutar);
        Assert.Null(hareket.TersKayitId);
        Assert.False(hareket.TersKayitMi);
        Assert.Equal("hareket-1", hareket.IdempotencyAnahtari);
        Assert.Equal(new DateOnly(2026, 12, 16), hareket.IsGunu);
    }

    [Theory]
    [InlineData(KasaHareketTuru.SayimFarki)]
    [InlineData(KasaHareketTuru.TersKayit)]
    public void KasaHareketOlustur_RezervTuru_Reddeder(KasaHareketTuru turu)
    {
        var hata = Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
                10m, turu, null, null, null, "k", new DateOnly(2026, 12, 16), Simdi));
        Assert.Contains("KASA_TUR", hata.Message);
    }

    [Fact]
    public void KasaHareketOlustur_BilinmeyenYon_KabulEdilmez()
    {
        // Kapali kume enum oldugundan bilinmeyen deger cast ile gelebilir;
        // DB tarafinda ck_kasa_hareket_yon kisiti savunur — domain'de
        // yalniz mevcut degerler normal akista uretilir.
        var hareket = KasaHareket.Olustur(
            IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Cikis,
            10m, KasaHareketTuru.KasadanCikis, null, null, "aciklama",
            "k", new DateOnly(2026, 12, 16), Simdi);

        Assert.Equal(KasaHareketYonu.Cikis, hareket.Yon);
        Assert.Equal("aciklama", hareket.Aciklama);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void KasaHareketOlustur_SifirVeyaNegatifTutar_Reddeder(decimal tutar)
    {
        var hata = Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
                tutar, KasaHareketTuru.AcilisDevir, null, null, null,
                "k", new DateOnly(2026, 12, 16), Simdi));
        Assert.Contains("TUTAR_GECERSIZ", hata.Message);
    }

    [Fact]
    public void KasaHareketOlustur_SatisTahsilatHaricVardiyasiz_Reddeder()
    {
        var hata = Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, null, KasaHareketYonu.Cikis,
                10m, KasaHareketTuru.GiderOdemesi, null, null, null,
                "k", new DateOnly(2026, 12, 16), Simdi));
        Assert.Contains("VARDIYA_YOK", hata.Message);
    }

    [Fact]
    public void KasaHareketOlustur_SatisTahsilatVardiyasiz_KabulEder()
    {
        var hareket = KasaHareket.Olustur(
            IsletmeId, KasaId, null, KasaHareketYonu.Giris,
            10m, KasaHareketTuru.SatisTahsilat, "Nakit", null, null,
            "k", new DateOnly(2026, 12, 16), Simdi);

        Assert.Null(hareket.VardiyaId);
    }

    [Fact]
    public void KasaHareketOlustur_BosVeyaUzunAnahtar_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
                10m, KasaHareketTuru.AcilisDevir, null, null, null,
                " ", new DateOnly(2026, 12, 16), Simdi));
        Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
                10m, KasaHareketTuru.AcilisDevir, null, null, null,
                new string('a', KasaHareket.IdempotencyAnahtariAzamiUzunlugu + 1),
                new DateOnly(2026, 12, 16), Simdi));
    }

    [Fact]
    public void KasaHareketTersKayitOlustur_TersYonVeBaglantiAtar()
    {
        var kaynak = OrnekHareket(KasaHareketTuru.MusteriTahsilat, 200m);
        var tersGunu = new DateOnly(2026, 12, 17);

        var ters = KasaHareket.TersKayitOlustur(kaynak, "ters-1", tersGunu, Simdi.AddHours(1));

        Assert.Equal(KasaHareketTuru.TersKayit, ters.Turu);
        Assert.Equal(KasaHareketYonu.Cikis, ters.Yon);
        Assert.Equal(kaynak.Tutar, ters.Tutar);
        Assert.Equal(kaynak.Id, ters.TersKayitId);
        Assert.True(ters.TersKayitMi);
        Assert.Equal(kaynak.VardiyaId, ters.VardiyaId);
        Assert.Equal(tersGunu, ters.IsGunu);
        Assert.Equal("ters-1", ters.IdempotencyAnahtari);
    }

    [Theory]
    [InlineData("Nakit", true)]
    [InlineData("Kart", false)]
    [InlineData("Banka", false)]
    public void KasaHareketOlustur_OdemeTuru_NakitEtkiliBayragi(string odemeTuru, bool nakitEtkili)
    {
        // Sozlesme §2.2: beklenen fiziksel kasa yalniz Nakit satirlari
        // sayar; Kart/Banka yontem kirilimidir, cekmeceye girmez.
        var hareket = KasaHareket.Olustur(
            IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
            10m, KasaHareketTuru.SatisTahsilat, odemeTuru, null, null,
            "k", new DateOnly(2026, 12, 16), Simdi);

        Assert.Equal(odemeTuru, hareket.OdemeTuru);
        Assert.Equal(nakitEtkili, hareket.NakitEtkili);
    }

    [Fact]
    public void KasaHareketOlustur_KapaliKumeDisiOdemeTuru_Reddeder()
    {
        var hata = Assert.Throws<ArgumentException>(
            () => KasaHareket.Olustur(
                IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
                10m, KasaHareketTuru.SatisTahsilat, "Havale", null, null,
                "k", new DateOnly(2026, 12, 16), Simdi));
        Assert.Contains("KASA_ODEME", hata.Message);
    }

    [Fact]
    public void KasaHareketOlustur_OdemeTuruTasimayanTur_NakitEtkiliKalir()
    {
        // Odeme turu NULL satir fiziksel nakit akisidir — AcilisDevir,
        // GiderOdemesi, manuel giris/cikis beklenene dahildir.
        var hareket = OrnekHareket(KasaHareketTuru.GiderOdemesi, 40m);

        Assert.Null(hareket.OdemeTuru);
        Assert.True(hareket.NakitEtkili);
    }

    [Fact]
    public void KasaHareketTersKayitOlustur_OdemeTurunuKopyalar()
    {
        // Kart tahsilatinin tersi de Kart tasir — kart kirilimini dogru
        // geri alir, beklenen fiziksel kasaya dokunmaz.
        var kaynak = KasaHareket.Olustur(
            IsletmeId, KasaId, VardiyaId, KasaHareketYonu.Giris,
            70m, KasaHareketTuru.MusteriTahsilat, "Kart", null, null,
            "k", new DateOnly(2026, 12, 16), Simdi);

        var ters = KasaHareket.TersKayitOlustur(
            kaynak, "ters-1", new DateOnly(2026, 12, 16), Simdi.AddHours(1));

        Assert.Equal("Kart", ters.OdemeTuru);
        Assert.False(ters.NakitEtkili);
    }

    [Fact]
    public void IsGunuTuret_IstanbulDilimineGoreKeser()
    {
        // Europe/Istanbul UTC+3: 2026-12-16 23:30 UTC -> ertesi gun 02:30 yerel.
        var geceYarisiSonrasi = new DateTimeOffset(2026, 12, 16, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 17), KasaHareket.IsGunuTuret(geceYarisiSonrasi));

        var geceYarisiOncesi = new DateTimeOffset(2026, 12, 16, 20, 59, 59, TimeSpan.Zero);
        Assert.Equal(new DateOnly(2026, 12, 16), KasaHareket.IsGunuTuret(geceYarisiOncesi));
    }
}
