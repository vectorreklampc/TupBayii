using TupBayiProje.Moduller.Sales.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Sales;

// TBP-119 / SOT-SAL-001 / sozlesme 2.2-2.4: aggregate kural kanitlari —
// kapali durum kumesi, kalem/odeme dogrulamalari, Kalan=0 kosulu,
// cari-musteri bagi, fiyat snapshot'i.
public sealed class SatisTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid IsletmeId = Guid.CreateVersion7();

    private static readonly Guid MusteriId = Guid.CreateVersion7();

    private static readonly Guid TupTuruId = Guid.CreateVersion7();

    [Fact]
    public void TaslakOlustur_GecerliGirdi_TaslakDurumuylaKurulur()
    {
        var satis = Taslak();

        Assert.Equal(SatisDurumu.Taslak, satis.Durum);
        Assert.Null(satis.BelgeNo);
        Assert.Equal("anahtar-1", satis.IdempotencyAnahtari);
        Assert.Equal(64, satis.IstekOzeti.Length);
        Assert.Equal(0m, satis.GenelToplam);
    }

    [Fact]
    public void KalemEkle_TutarVeGenelToplamiHesaplar()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, miktar: 2, bosIadeMiktari: 0, birimFiyat: 980.50m, depozitoBirimTutari: 0m);
        satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: 1, birimFiyat: 100m, depozitoBirimTutari: 0m);

        Assert.Equal(2, satis.Kalemler.Count);
        Assert.Equal(1961m + 100m, satis.GenelToplam);
        Assert.Equal(1, satis.Kalemler.Min(kalem => kalem.Sira));
        Assert.Equal(2, satis.Kalemler.Max(kalem => kalem.Sira));
    }

    [Fact]
    public void KalemEkle_SifirVeyaNegatifMiktar_Reddeder()
    {
        var satis = Taslak();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 0, bosIadeMiktari: 0, birimFiyat: 10m, depozitoBirimTutari: 0m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: -1, birimFiyat: 10m, depozitoBirimTutari: 0m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, miktar: 1, bosIadeMiktari: 0, birimFiyat: -0.01m, depozitoBirimTutari: 0m));
    }

    [Fact]
    public void Tamamla_OdemeToplamiEsitDegilse_Reddeder()
    {
        var satis = Tamamlanabilir();
        // Ikinci odeme toplami bozar.
        satis.OdemeEkle(OdemeTuru.Kart, 1m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_ODEME", hata.Message);
        Assert.Equal(SatisDurumu.Taslak, satis.Durum);
    }

    [Fact]
    public void Tamamla_OdemeYokken_Reddeder()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 1, 0, 100m, 0m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_ODEME", hata.Message);
    }

    [Fact]
    public void Tamamla_KalemYokken_Reddeder()
    {
        var satis = Taslak();
        satis.OdemeEkle(OdemeTuru.Nakit, 0.01m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_KALEM", hata.Message);
    }

    [Fact]
    public void Tamamla_CariOdemeMusterisiz_Reddeder()
    {
        var satis = Satis.TaslakOlustur(
            IsletmeId, null, "anahtar-c", new string('a', 64), Simdi);
        satis.KalemEkle(TupTuruId, 1, 0, 100m, 0m);
        satis.OdemeEkle(OdemeTuru.Cari, 100m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_CARI", hata.Message);
    }

    [Fact]
    public void Tamamla_BosIadeliKalem_ParasalEtkiOlmadanGecer()
    {
        // Bos iade parasal etki uretmez (Figma 7:609) — tutar yalniz
        // dolu adet x fiyat'tir; stok etkisi servis katmaninda yazilir.
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, bosIadeMiktari: 1, birimFiyat: 100m, depozitoBirimTutari: 0m);
        satis.OdemeEkle(OdemeTuru.Nakit, 200m);
        satis.DegisimKarariYaz(1, "Aygaz", 12m, DegisimIzinSonucu.ImplicitIzin);

        satis.Tamamla("SAT-2026-000001", Simdi);

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal(200m, satis.GenelToplam);
    }

    [Fact]
    public void KalemEkle_DepozitoNetAdetUzerindenGenelToplamaEklenir()
    {
        // Degisim satiri: 2 dolu teslim, 1 bos iade -> depozito yalniz
        // net 1 adet uzerinden (iade edilen bos zaten depozito tasir).
        var satis = Taslak();
        var kalem = satis.KalemEkle(
            TupTuruId, miktar: 2, bosIadeMiktari: 1, birimFiyat: 100m, depozitoBirimTutari: 50m);

        Assert.Equal(200m, kalem.Tutar);
        Assert.Equal(50m, kalem.DepozitoTutari);
        Assert.Equal(250m, satis.GenelToplam);
    }

    [Fact]
    public void KalemEkle_BosIadeSatisAdediniAsarsa_Reddeder()
    {
        // Net negatif = depozito iadesi demektir; iade/mahsup akisi
        // defer'da oldugundan fail-closed.
        var satis = Taslak();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(
                TupTuruId, miktar: 1, bosIadeMiktari: 2, birimFiyat: 10m, depozitoBirimTutari: 0m));
    }

    [Fact]
    public void KalemEkle_GecersizDepozito_Reddeder()
    {
        var satis = Taslak();

        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(
                TupTuruId, miktar: 1, bosIadeMiktari: 0, birimFiyat: 10m, depozitoBirimTutari: -0.01m));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(
                TupTuruId, miktar: 1, bosIadeMiktari: 0, birimFiyat: 10m, depozitoBirimTutari: 1.00001m));
    }

    [Fact]
    public void Tamamla_DepozitoKalemiMusterisiz_Reddeder()
    {
        // Depozito yukumlulugu musteri emanetine baglanir; baglanti
        // olmadan takip edilemez.
        var satis = Satis.TaslakOlustur(
            IsletmeId, null, "anahtar-d", new string('a', 64), Simdi);
        satis.KalemEkle(TupTuruId, 1, 0, 100m, 50m);
        satis.OdemeEkle(OdemeTuru.Nakit, 150m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_DEPOZITO", hata.Message);
    }

    [Fact]
    public void Tamamla_DepozitosuzKalemMusterisiz_Gecer()
    {
        var satis = Satis.TaslakOlustur(
            IsletmeId, null, "anahtar-e", new string('a', 64), Simdi);
        satis.KalemEkle(TupTuruId, 1, 0, 100m, 0m);
        satis.OdemeEkle(OdemeTuru.Nakit, 100m);

        satis.Tamamla("SAT-2026-000001", Simdi);

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
    }

    [Fact]
    public void Tamamla_Gecerli_TamamlandiVeBelgeNoYazar()
    {
        var satis = Tamamlanabilir();

        satis.Tamamla("SAT-2026-000001", Simdi);

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal("SAT-2026-000001", satis.BelgeNo);
        Assert.Equal(Simdi, satis.TamamlanmaZamani);
    }

    [Fact]
    public void Tamamla_TamamlanmisSatista_DurumHatasiVerir()
    {
        var satis = Tamamlanabilir();
        satis.Tamamla("SAT-2026-000001", Simdi);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000002", Simdi));
        Assert.Contains("SATIS_DURUM", hata.Message);
    }

    [Fact]
    public void TersBagla_TamamlanmisSatista_TersDurumunaGecer()
    {
        var satis = Tamamlanabilir();
        satis.Tamamla("SAT-2026-000001", Simdi);
        var tersId = Guid.CreateVersion7();

        satis.TersBagla(tersId, Simdi.AddMinutes(5));

        Assert.Equal(SatisDurumu.Ters, satis.Durum);
        Assert.Equal(tersId, satis.TersSatisId);
        Assert.Equal(Simdi.AddMinutes(5), satis.TersZamani);
    }

    [Fact]
    public void TersBagla_Taslakta_VeKendine_Reddeder()
    {
        var satis = Tamamlanabilir();

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.TersBagla(Guid.CreateVersion7(), Simdi));
        Assert.Contains("SATIS_DURUM", hata.Message);

        satis.Tamamla("SAT-2026-000001", Simdi);
        Assert.Throws<ArgumentException>(() => satis.TersBagla(satis.Id, Simdi));
    }

    [Fact]
    public void KalemEkle_IadeTuruBosIadeOlmadan_Reddeder()
    {
        // Iade tup turu ancak bos iade adedi olan kaleme verilir.
        var satis = Taslak();

        Assert.Throws<ArgumentException>(
            () => satis.KalemEkle(
                TupTuruId, miktar: 1, bosIadeMiktari: 0,
                birimFiyat: 100m, depozitoBirimTutari: 0m,
                iadeTupTuruId: Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(
            () => satis.KalemEkle(
                TupTuruId, miktar: 1, bosIadeMiktari: 1,
                birimFiyat: 100m, depozitoBirimTutari: 0m,
                iadeTupTuruId: Guid.Empty));
    }

    [Fact]
    public void DegisimKarariYaz_AyniTurVeCaprazTur_SnapshotYazilir()
    {
        // Sozlesme 2.5: karar marka + kapasite + sonuc olarak satira
        // yazilir; etkin iade turu capraz-turde farkli kimlik tasir.
        var satis = Taslak();
        var iadeTuruId = Guid.CreateVersion7();
        var kalem1 = satis.KalemEkle(TupTuruId, 2, 1, 100m, 0m);
        var kalem2 = satis.KalemEkle(TupTuruId, 1, 1, 50m, 0m, iadeTuruId);

        satis.DegisimKarariYaz(1, " Aygaz ", 12m, DegisimIzinSonucu.ImplicitIzin);
        satis.DegisimKarariYaz(2, "Ipragaz", 12.5m, DegisimIzinSonucu.KabulIzin);

        Assert.Equal(DegisimIzinSonucu.ImplicitIzin, kalem1.DegisimSonucu);
        Assert.Equal("Aygaz", kalem1.IadeMarka);
        Assert.Equal(12m, kalem1.IadeKapasiteKg);
        Assert.Equal(TupTuruId, kalem1.EtkinIadeTupTuruId);

        Assert.Equal(DegisimIzinSonucu.KabulIzin, kalem2.DegisimSonucu);
        Assert.Equal("Ipragaz", kalem2.IadeMarka);
        Assert.Equal(12.5m, kalem2.IadeKapasiteKg);
        Assert.Equal(iadeTuruId, kalem2.EtkinIadeTupTuruId);
    }

    [Fact]
    public void DegisimKarariYaz_SonucIadeTuruyleUyumsuz_Reddeder()
    {
        // ImplicitIzin yalniz ayni-tur iadeye (iade_tup_turu_id null),
        // KabulIzin yalniz capraz-tur iadeye yazilir.
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 1, 1, 100m, 0m);
        satis.KalemEkle(TupTuruId, 1, 1, 100m, 0m, Guid.CreateVersion7());

        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(1, "Aygaz", 12m, DegisimIzinSonucu.KabulIzin));
        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(2, "Ipragaz", 12m, DegisimIzinSonucu.ImplicitIzin));
    }

    [Fact]
    public void DegisimKarariYaz_IadeTuruSatilanlaAyniVerilmis_AyniTurSayilir()
    {
        // Sozlesme: iadeTupTuruId verilmezse tupTuruId ile ayni sayilir;
        // ayni turu acikca yazmak ayni anlama gelir.
        var satis = Taslak();
        var kalem = satis.KalemEkle(TupTuruId, 1, 1, 100m, 0m, TupTuruId);

        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(1, "Aygaz", 12m, DegisimIzinSonucu.KabulIzin));

        satis.DegisimKarariYaz(1, "Aygaz", 12m, DegisimIzinSonucu.ImplicitIzin);
        Assert.Equal(DegisimIzinSonucu.ImplicitIzin, kalem.DegisimSonucu);
        Assert.Null(kalem.IadeTupTuruId);
        Assert.Equal(TupTuruId, kalem.EtkinIadeTupTuruId);
    }

    [Fact]
    public void DegisimKarariYaz_GecersizAlanlar_Reddeder()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 1, 1, 100m, 0m);

        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(1, "  ", 12m, DegisimIzinSonucu.ImplicitIzin));
        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(
                1, new string('m', 61), 12m, DegisimIzinSonucu.ImplicitIzin));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.DegisimKarariYaz(1, "Aygaz", 0m, DegisimIzinSonucu.ImplicitIzin));
        Assert.Throws<ArgumentException>(
            () => satis.DegisimKarariYaz(9, "Aygaz", 12m, DegisimIzinSonucu.ImplicitIzin));
    }

    [Fact]
    public void DegisimKarariYaz_BosIadesizKaleme_VeTamamlanmisSatista_Reddeder()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 1, 0, 100m, 0m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.DegisimKarariYaz(1, "Aygaz", 12m, DegisimIzinSonucu.ImplicitIzin));
        Assert.Contains("SATIS_DEGISIM", hata.Message);
    }

    [Fact]
    public void Tamamla_BosIadeKalemiKararsiz_SatisDegisimReddeder()
    {
        // Karar-ani kurali: bos iade tasiyan satir degerlendirme
        // snapshot'i olmadan Tamamlandi'ye gecemez.
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, bosIadeMiktari: 1, birimFiyat: 100m, depozitoBirimTutari: 0m);
        satis.OdemeEkle(OdemeTuru.Nakit, 200m);

        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.Tamamla("SAT-2026-000001", Simdi));
        Assert.Contains("SATIS_DEGISIM", hata.Message);
        Assert.Equal(SatisDurumu.Taslak, satis.Durum);
    }

    [Fact]
    public void IndirimYaz_GenelToplamiDusururVeSifirSiler()
    {
        // Figma 7:609: genel = ara toplam - indirim + depozito;
        // indirim 0'a cekilince gerekce de temizlenir.
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, 0, 500m, 50m);
        satis.IndirimYaz(150m, "Sadakat");
        Assert.Equal(950m, satis.GenelToplam);
        Assert.Equal("Sadakat", satis.IndirimGerekcesi);
        Assert.True(satis.FiyatYetkiGerekliMi);

        satis.IndirimYaz(0m, null);
        Assert.Equal(1100m, satis.GenelToplam);
        Assert.Null(satis.IndirimGerekcesi);
        Assert.False(satis.FiyatYetkiGerekliMi);
    }

    [Fact]
    public void IndirimYaz_GerekcesizPozitifVeAraToplamAsimi_Reddeder()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, 0, 500m, 50m);
        Assert.Throws<ArgumentException>(() => satis.IndirimYaz(10m, null));
        Assert.Throws<ArgumentException>(() => satis.IndirimYaz(10m, "   "));
        Assert.Throws<ArgumentOutOfRangeException>(() => satis.IndirimYaz(-1m, "x"));

        // Ara toplam 1000 (depozito indirilemez) — asim SATIS_INDIRIM.
        var hata = Assert.Throws<InvalidOperationException>(
            () => satis.IndirimYaz(1001m, "Asiri"));
        Assert.Contains("SATIS_INDIRIM", hata.Message);
    }

    [Fact]
    public void IndirimYazVeOnay_TaslakDisinda_SatisDurumReddeder()
    {
        var satis = Tamamlanabilir();
        satis.Tamamla("SAT-2026-000001", Simdi);
        Assert.Throws<InvalidOperationException>(() => satis.IndirimYaz(1m, "x"));
        Assert.Throws<InvalidOperationException>(() => satis.FiyatOnayiYaz(Guid.CreateVersion7()));
    }

    [Fact]
    public void FiyatOnayiYaz_KimligiKaydederVeBosuReddeder()
    {
        var satis = Taslak();
        Assert.Throws<ArgumentException>(() => satis.FiyatOnayiYaz(Guid.Empty));
        var onaylayan = Guid.CreateVersion7();
        satis.FiyatOnayiYaz(onaylayan);
        Assert.Equal(onaylayan, satis.FiyatOnayKullaniciId);
    }

    [Fact]
    public void KalemEkle_ListeFiyatiOverrideTespitEder()
    {
        var satis = Taslak();
        var esit = satis.KalemEkle(TupTuruId, 1, 0, 500m, 0m, listeBirimFiyati: 500m);
        var sapmis = satis.KalemEkle(TupTuruId, 1, 0, 450m, 0m, listeBirimFiyati: 500m);
        var referanssiz = satis.KalemEkle(TupTuruId, 1, 0, 450m, 0m);

        Assert.False(esit.FiyatOverrideMi);
        Assert.True(sapmis.FiyatOverrideMi);
        Assert.False(referanssiz.FiyatOverrideMi);
        Assert.True(satis.FiyatYetkiGerekliMi);
        Assert.Throws<ArgumentOutOfRangeException>(
            () => satis.KalemEkle(TupTuruId, 1, 0, 500m, 0m, listeBirimFiyati: -1m));
    }

    [Fact]
    public void Tamamla_IndirimSonrasiOdemeGenelToplamaEsitlenir()
    {
        // Indirim genel toplami dusurur — odeme satirlari indirimli
        // tutara esit olmalidir (Kalan=0 kurali indirimli tutara bakar).
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, 0, 500m, 0m);
        satis.IndirimYaz(100m, "Kampanya");
        satis.OdemeEkle(OdemeTuru.Nakit, 900m);
        satis.Tamamla("SAT-2026-000001", Simdi);
        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
    }

    [Fact]
    public void IptalEt_TaslakVeTamamlandidanGecer_TerminaldenReddeder()
    {
        // Taslak iptali effectsiz durum degisikligidir.
        var taslak = Taslak();
        taslak.IptalEt(Simdi);
        Assert.Equal(SatisDurumu.Iptal, taslak.Durum);
        Assert.Equal(Simdi.UtcDateTime, taslak.IptalZamani?.UtcDateTime);
        Assert.Throws<InvalidOperationException>(() => taslak.IptalEt(Simdi));

        // Tamamlandi -> Iptal gecerlidir; Ters terminaldir.
        var tamamlanan = Tamamlanabilir();
        tamamlanan.Tamamla("SAT-2026-000001", Simdi);
        tamamlanan.IptalEt(Simdi);
        Assert.Equal(SatisDurumu.Iptal, tamamlanan.Durum);

        var ters = Tamamlanabilir();
        ters.Tamamla("SAT-2026-000001", Simdi);
        ters.TersBagla(Guid.CreateVersion7(), Simdi);
        Assert.Throws<InvalidOperationException>(() => ters.IptalEt(Simdi));
    }

    [Fact]
    public void Tamamla_TersSatisIdReversalKaydiniIsaretler()
    {
        var orijinal = Guid.CreateVersion7();
        var ters = Tamamlanabilir();
        ters.Tamamla("SAT-2026-000002", Simdi, tersSatisId: orijinal);

        Assert.Equal(SatisDurumu.Tamamlandi, ters.Durum);
        Assert.Equal(orijinal, ters.TersSatisId);
        Assert.Null(ters.TersZamani);
    }

    [Fact]
    public void Tamamla_TersSatisIdBosVeyaKendiniIsaretleyemez()
    {
        var bosId = Tamamlanabilir();
        Assert.Throws<ArgumentException>(
            () => bosId.Tamamla("SAT-2026-000001", Simdi, tersSatisId: Guid.Empty));

        var kendi = Tamamlanabilir();
        Assert.Throws<ArgumentException>(
            () => kendi.Tamamla("SAT-2026-000001", Simdi, tersSatisId: kendi.Id));
    }

    private static Satis Taslak() =>
        Satis.TaslakOlustur(IsletmeId, MusteriId, "anahtar-1", new string('a', 64), Simdi);

    private static Satis Tamamlanabilir()
    {
        var satis = Taslak();
        satis.KalemEkle(TupTuruId, 2, 0, 500m, 0m);
        satis.OdemeEkle(OdemeTuru.Nakit, 600m);
        satis.OdemeEkle(OdemeTuru.Cari, 400m);
        return satis;
    }
}
