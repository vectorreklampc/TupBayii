using System.Data.Common;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Fleet.Domain;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Orders.Sozlesmeler;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Reporting.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-184 / SOT-DEL-001 + SOT-ORD-002 + SOT-FLT-001 + SOT-REP-001 +
// Rapor-ve-Bildirim sozlesmesi 2-4: teslimat performans raporu
// Delivery'nin rapor_teslimat_gun projection'indan, kurye raporu
// Reporting'in anlik kompozisyonundan (Orders gorevleri + Delivery
// denemeleri + Fleet araclari) gelir. Gun siniri Europe/Istanbul'dur.
// Teslimat gecisleri sahip contract'in (TeslimatSozlesmeUyarlayici)
// kendisiyle yapilir; projection'i besleyen yol uretimdekiyle aynidir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TeslimatRaporApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string PerformansYolu = "/api/v1/teslimat-raporlari/performans";
    private const string KuryeDispatchYolu = "/api/v1/teslimat-raporlari/kurye-dispatch";
    private const string IkiGun = "?baslangic=2026-12-28&bitis=2026-12-29";

    // Projection'dan onceki son katalog surumu — yukseltme testi icin.
    private const string OncekiSurum = "20261231080000_RaporKasaNetKirilim";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Dun = Simdi.AddDays(-1);

    // Istanbul'da 29 Aralik 00:00 = 28 Aralik 21:00 UTC.
    private static readonly DateTimeOffset GeceYarisi = new(2026, 12, 28, 21, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
        .. DeliveryMigrationAdimlari.Adimlar,
    ];

    private static readonly string SonSurum = TumAdimlar.MaxBy(a => a.SurumId)!.SurumId;

    [Fact]
    public async Task Performans_DoluVeri_GunlukKirilimVeNedenler()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor");
        await DoluVeriKurAsync(await ortam.SahneKurAsync());

        var govde = await BasariliAsync(ortam, PerformansYolu + IkiGun, belirtec);

        ZamanKontrol(Simdi, govde.GetProperty("uretilmeZamani"));
        ZamanKontrol(Simdi, govde.GetProperty("kaynakVersiyon"));

        var satirlar = Dizi(govde, "satirlar");
        Assert.Equal(2, satirlar.Count);
        PerformansKontrol(satirlar[0], "2026-12-28", teslim: 1, basarisiz: 1, bos: 2);
        PerformansKontrol(satirlar[1], "2026-12-29", teslim: 1, basarisiz: 0, bos: 3);
        // Teslim edilenle her zaman ayni olan sayi raporda yer almaz.
        Assert.False(satirlar[0].TryGetProperty("kanitliTeslimatAdet", out _));

        // Neden kirilimi DENEME kapanisindan gelir: sonradan teslim
        // edilen ve hala Yolda olan teslimatlarin denemeleri de gorunur.
        var nedenler = Dizi(govde, "nedenler");
        Assert.Equal(2, nedenler.Count);
        NedenKontrol(nedenler[0], "2026-12-28", "MUSTERI_YOK", 2);
        NedenKontrol(nedenler[1], "2026-12-29", "ODEME_REDDI", 1);
    }

    [Fact]
    public async Task Performans_GeceYarisi_IstanbulGunuEsastir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.gece");
        var sahne = await ortam.SahneKurAsync();

        var once = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(0, once, Dun);
        await sahne.TeslimEtAsync(once, 1, GeceYarisi.AddSeconds(-1));
        var sonra = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(1, sonra, Dun);
        await sahne.TeslimEtAsync(sonra, 4, GeceYarisi);

        var govde = await BasariliAsync(ortam, PerformansYolu + IkiGun, belirtec);

        var satirlar = Dizi(govde, "satirlar");
        Assert.Equal(2, satirlar.Count);
        PerformansKontrol(satirlar[0], "2026-12-28", teslim: 1, basarisiz: 0, bos: 1);
        PerformansKontrol(satirlar[1], "2026-12-29", teslim: 1, basarisiz: 0, bos: 4);
    }

    [Fact]
    public async Task Performans_YalnizBasarisizDeneme_GunSatiriVeDamgaIlerler()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.deneme");
        var sahne = await ortam.SahneKurAsync();

        var teslim = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(0, teslim, Dun);
        await sahne.TeslimEtAsync(teslim, 0, Dun);
        // Teslimat Yolda'da kalir: yalniz deneme kapanir.
        var bekleyen = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(1, bekleyen, Dun);
        await sahne.BasarisizBildirAsync(bekleyen, BasarisizlikNedeni.AdresHatali, Simdi);

        var govde = await BasariliAsync(ortam, PerformansYolu + IkiGun, belirtec);

        ZamanKontrol(Simdi, govde.GetProperty("kaynakVersiyon"));
        var satirlar = Dizi(govde, "satirlar");
        Assert.Equal(2, satirlar.Count);
        PerformansKontrol(satirlar[1], "2026-12-29", teslim: 0, basarisiz: 0, bos: 0);
        NedenKontrol(Assert.Single(Dizi(govde, "nedenler")), "2026-12-29", "ADRES_HATALI", 1);
    }

    [Fact]
    public async Task Performans_TekGunAraligi_YalnizOGunuDondurur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.gun");
        await DoluVeriKurAsync(await ortam.SahneKurAsync());

        var govde = await BasariliAsync(
            ortam, PerformansYolu + "?baslangic=2026-12-28&bitis=2026-12-28", belirtec);

        PerformansKontrol(
            Assert.Single(Dizi(govde, "satirlar")), "2026-12-28", teslim: 1, basarisiz: 1, bos: 2);
        NedenKontrol(Assert.Single(Dizi(govde, "nedenler")), "2026-12-28", "MUSTERI_YOK", 2);
        // kaynakVersiyon aralik disindaki kayitlari da kapsar.
        ZamanKontrol(Simdi, govde.GetProperty("kaynakVersiyon"));
    }

    // En fazla gun sayisi: performans 92, kurye 31.
    [Theory]
    [InlineData(PerformansYolu, "2026-10-01", "2026-12-31", HttpStatusCode.OK)]
    [InlineData(PerformansYolu, "2026-09-30", "2026-12-31", HttpStatusCode.BadRequest)]
    [InlineData(PerformansYolu, "9999-12-01", "9999-12-31", HttpStatusCode.OK)]
    [InlineData(PerformansYolu, "0001-01-01", "0001-01-02", HttpStatusCode.OK)]
    [InlineData(PerformansYolu, "2026-12-29", "2026-12-28", HttpStatusCode.BadRequest)]
    [InlineData(PerformansYolu, "29.12.2026", "2026-12-29", HttpStatusCode.BadRequest)]
    [InlineData(KuryeDispatchYolu, "2026-12-01", "2026-12-31", HttpStatusCode.OK)]
    [InlineData(KuryeDispatchYolu, "2026-11-30", "2026-12-31", HttpStatusCode.BadRequest)]
    [InlineData(KuryeDispatchYolu, "9999-12-01", "9999-12-31", HttpStatusCode.OK)]
    [InlineData(KuryeDispatchYolu, "0001-01-01", "0001-01-02", HttpStatusCode.OK)]
    [InlineData(KuryeDispatchYolu, "2026-12-29", "2026-12-28", HttpStatusCode.BadRequest)]
    [InlineData(KuryeDispatchYolu, "bozuk", "2026-12-29", HttpStatusCode.BadRequest)]
    [InlineData(KuryeDispatchYolu, null, null, HttpStatusCode.BadRequest)]
    public async Task Rapor_AralikSinirlari(
        string yol, string? baslangic, string? bitis, HttpStatusCode beklenen)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.aralik");
        await DoluVeriKurAsync(await ortam.SahneKurAsync());

        var sorgu = baslangic is null ? string.Empty : $"?baslangic={baslangic}&bitis={bitis}";
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol + sorgu, belirtec);

        Assert.Equal(beklenen, yanit.StatusCode);
    }

    [Fact]
    public async Task KuryeDispatch_DoluVeri_KuryeAracVeKaynakDamgalari()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor");
        var sahne = await ortam.SahneKurAsync();
        await DoluVeriKurAsync(sahne);

        var govde = await BasariliAsync(ortam, KuryeDispatchYolu + IkiGun, belirtec);

        ZamanKontrol(Simdi, govde.GetProperty("uretilmeZamani"));
        Assert.Equal("2026-12-28", govde.GetProperty("baslangic").GetString());
        Assert.Equal("2026-12-29", govde.GetProperty("bitis").GetString());
        var damgalar = govde.GetProperty("kaynakVersiyonlari");
        ZamanKontrol(Simdi, damgalar.GetProperty("dispatch"));
        ZamanKontrol(Simdi, damgalar.GetProperty("filo"));
        ZamanKontrol(Simdi, damgalar.GetProperty("teslimat"));
        Assert.Equal(1, govde.GetProperty("bekleyenGorevAdedi").GetInt32());

        // Kurye1'in denemeleri: sonradan teslim ettigi gorevde bir,
        // hala yolda olan gorevde bir basarisiz.
        Assert.Equal(2, Dizi(govde, "kuryeler").Count);
        KuryeKontrol(
            govde, sahne.Kurye1, atanmis: 1, tamamlanan: 1, iptal: 0, basarisiz: 0, deneme: 2);
        KuryeKontrol(
            govde, sahne.Kurye2, atanmis: 0, tamamlanan: 1, iptal: 1, basarisiz: 1, deneme: 1);

        var araclar = Dizi(govde, "araclar");
        Assert.Equal(3, araclar.Count);
        AracKontrol(araclar[0], "34 AAA 001", 500m, aktif: true, gorev: 1, gerekliKg: 120m);
        AracKontrol(araclar[1], "34 AAA 002", 300m, aktif: false, gorev: 0, gerekliKg: 0m);
        // Gorevi olmayan arac da 0/0 ile listelenir.
        AracKontrol(araclar[2], "34 AAA 003", 200m, aktif: true, gorev: 0, gerekliKg: 0m);
    }

    [Fact]
    public async Task KuryeDispatch_AralikDisi_SayilmazAktifGorevAnliktir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor.aralik");
        var sahne = await ortam.SahneKurAsync();
        await DoluVeriKurAsync(sahne);

        var bugun = await BasariliAsync(
            ortam, KuryeDispatchYolu + "?baslangic=2026-12-29&bitis=2026-12-29", belirtec);
        KuryeKontrol(
            bugun, sahne.Kurye1, atanmis: 1, tamamlanan: 0, iptal: 0, basarisiz: 0, deneme: 1);
        KuryeKontrol(
            bugun, sahne.Kurye2, atanmis: 0, tamamlanan: 1, iptal: 0, basarisiz: 0, deneme: 0);

        // Aralikta izi olmayan kurye ancak aktif gorevi varsa listelenir.
        var eski = await BasariliAsync(
            ortam, KuryeDispatchYolu + "?baslangic=2026-11-01&bitis=2026-11-30", belirtec);
        Assert.Single(Dizi(eski, "kuryeler"));
        KuryeKontrol(
            eski, sahne.Kurye1, atanmis: 1, tamamlanan: 0, iptal: 0, basarisiz: 0, deneme: 0);
        Assert.Equal(1, eski.GetProperty("bekleyenGorevAdedi").GetInt32());
    }

    [Fact]
    public async Task KuryeDispatch_GeceYarisi_IstanbulGunuEsastir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor.gece");
        var sahne = await ortam.SahneKurAsync();

        // Deneme gece yarisindan bir saniye once, gorev tam gece yarisi
        // kapanir.
        var gorev = await sahne.GorevAcAsync(0, sahne.Kurye1, 0, 120m, Dun);
        await sahne.YolaCikarAsync(0, gorev, Dun);
        await sahne.BasarisizBildirAsync(
            gorev, BasarisizlikNedeni.MusteriYok, GeceYarisi.AddSeconds(-1));
        await sahne.TeslimatiKapatAsync(gorev, GeceYarisi);
        await sahne.GorevKapatAsync(gorev, GorevDurumu.Basarisiz, GeceYarisi);

        var onceki = await BasariliAsync(
            ortam, KuryeDispatchYolu + "?baslangic=2026-12-28&bitis=2026-12-28", belirtec);
        KuryeKontrol(
            onceki, sahne.Kurye1, atanmis: 0, tamamlanan: 0, iptal: 0, basarisiz: 0, deneme: 1);
        var sonraki = await BasariliAsync(
            ortam, KuryeDispatchYolu + "?baslangic=2026-12-29&bitis=2026-12-29", belirtec);
        KuryeKontrol(
            sonraki, sahne.Kurye1, atanmis: 0, tamamlanan: 0, iptal: 0, basarisiz: 1, deneme: 0);
    }

    [Fact]
    public async Task KuryeDispatch_YenidenAtama_DenemeOnuYapanKuryeyeYazilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor.atama");
        var sahne = await ortam.SahneKurAsync();

        // Kurye2'nin gorevi yola cikmadan iptal edilir; ayni siparisin
        // teslimati Kurye1'in gorevine baglanir ve onda iki kez basarisiz
        // olduktan sonra teslim edilir.
        var ilkGorev = await sahne.GorevAcAsync(0, sahne.Kurye2, 0, 60m, Dun);
        await sahne.BaslatVeYukleAsync(0, ilkGorev, Dun);
        await sahne.GorevKapatAsync(ilkGorev, GorevDurumu.Iptal, Dun);
        var yeniGorev = await sahne.GorevAcAsync(0, sahne.Kurye1, 0, 60m, Dun);
        await sahne.YolaCikarAsync(0, yeniGorev, Dun);
        await sahne.BasarisizBildirAsync(yeniGorev, BasarisizlikNedeni.MusteriYok, Simdi);
        await sahne.TekrarDeneAsync(yeniGorev, Simdi);
        await sahne.BasarisizBildirAsync(yeniGorev, BasarisizlikNedeni.Diger, Simdi);
        await sahne.TekrarDeneAsync(yeniGorev, Simdi);
        await sahne.TeslimEtAsync(yeniGorev, 1, Simdi);
        await sahne.GorevKapatAsync(yeniGorev, GorevDurumu.Tamamlandi, Simdi);

        var govde = await BasariliAsync(ortam, KuryeDispatchYolu + IkiGun, belirtec);

        KuryeKontrol(
            govde, sahne.Kurye1, atanmis: 0, tamamlanan: 1, iptal: 0, basarisiz: 0, deneme: 2);
        KuryeKontrol(
            govde, sahne.Kurye2, atanmis: 0, tamamlanan: 0, iptal: 1, basarisiz: 0, deneme: 0);
    }

    [Fact]
    public async Task KuryeDispatch_YalnizFiloVar_DigerDamgalarNull()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor.filo");
        await ortam.SahneKurAsync();

        var govde = await BasariliAsync(ortam, KuryeDispatchYolu + IkiGun, belirtec);

        var damgalar = govde.GetProperty("kaynakVersiyonlari");
        Assert.Equal(JsonValueKind.Null, damgalar.GetProperty("dispatch").ValueKind);
        Assert.Equal(JsonValueKind.Null, damgalar.GetProperty("teslimat").ValueKind);
        ZamanKontrol(Simdi, damgalar.GetProperty("filo"));
        Assert.Empty(Dizi(govde, "kuryeler"));
        Assert.Equal(3, Dizi(govde, "araclar").Count);
    }

    [Theory]
    [InlineData(PerformansYolu + IkiGun)]
    [InlineData(KuryeDispatchYolu + IkiGun)]
    public async Task Rapor_KaynakYok_RaporKaynakYok(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("RAPOR_KAYNAK_YOK", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(PerformansYolu + IkiGun)]
    [InlineData(KuryeDispatchYolu + IkiGun)]
    public async Task Rapor_YetkisizVeOperator_KararliRet(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.IsletmeKurAsync();

        using var kimsesiz = await ortam.IstekAsync(HttpMethod.Get, yol);
        Assert.Equal(HttpStatusCode.Unauthorized, kimsesiz.StatusCode);

        await ortam.OperatorEkleAsync("op.tes.rapor");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("op.tes.rapor");
        using var operatorYanit = await ortam.IstekAsync(HttpMethod.Get, yol, operatorBelirtec);
        Assert.Equal(HttpStatusCode.Forbidden, operatorYanit.StatusCode);
    }

    // INV-TEN-001/004: iki tenant'ta da veri vardir; her biri yalniz
    // kendi satirlarini gorur.
    [Fact]
    public async Task Rapor_IkiTenantDolu_HerBiriYalnizKendiVerisiniGorur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var ilkBelirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.t1");
        var ilk = await ortam.SahneKurAsync();
        await DoluVeriKurAsync(ilk);

        var ikinciHazirlik = await ortam.YeniTenantAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync(
            "tes.rapor.t2", ikinciHazirlik.TenantId);
        var ikinci = await ortam.SahneKurAsync(ikinciHazirlik);
        var gorev = await ikinci.GorevAcAsync(0, ikinci.Kurye1, 0, 10m, Dun);
        await ikinci.YolaCikarAsync(0, gorev, Dun);
        await ikinci.TeslimEtAsync(gorev, 7, Dun);
        await ikinci.GorevKapatAsync(gorev, GorevDurumu.Tamamlandi, Dun);

        var ikinciPerformans = await BasariliAsync(ortam, PerformansYolu + IkiGun, ikinciBelirtec);
        PerformansKontrol(
            Assert.Single(Dizi(ikinciPerformans, "satirlar")),
            "2026-12-28", teslim: 1, basarisiz: 0, bos: 7);
        Assert.Empty(Dizi(ikinciPerformans, "nedenler"));
        var ikinciKurye = await BasariliAsync(ortam, KuryeDispatchYolu + IkiGun, ikinciBelirtec);
        Assert.Single(Dizi(ikinciKurye, "kuryeler"));
        KuryeKontrol(
            ikinciKurye, ikinci.Kurye1, atanmis: 0, tamamlanan: 1, iptal: 0, basarisiz: 0, deneme: 0);

        var ilkPerformans = await BasariliAsync(ortam, PerformansYolu + IkiGun, ilkBelirtec);
        PerformansKontrol(
            Dizi(ilkPerformans, "satirlar")[0], "2026-12-28", teslim: 1, basarisiz: 1, bos: 2);
        var ilkKurye = await BasariliAsync(ortam, KuryeDispatchYolu + IkiGun, ilkBelirtec);
        Assert.DoesNotContain(
            Dizi(ilkKurye, "kuryeler"),
            k => k.GetProperty("kuryeId").GetGuid() == ikinci.Kurye1);
    }

    [Fact]
    public async Task Projection_IadeKapanisi_TeslimatiIkinciKezSaymaz()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        var gorev = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(0, gorev, Dun);
        await sahne.TeslimEtAsync(gorev, 2, Dun);

        await sahne.IadeKapatAsync(gorev, Simdi);

        var satir = Assert.Single(await sahne.ProjectionAsync());
        Assert.Equal(new DateOnly(2026, 12, 28), satir.IsGunu);
        Assert.Equal(1, satir.TeslimEdilenAdet);
        Assert.Equal(2, satir.AlinanBosToplam);
    }

    [Fact]
    public async Task Projection_DogrudanYazim_Reddedilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        await DoluVeriKurAsync(sahne);

        foreach (var sql in new[]
        {
            "UPDATE tup.rapor_teslimat_gun SET teslim_edilen_adet = teslim_edilen_adet + 1",
            "DELETE FROM tup.rapor_teslimat_gun",
            "INSERT INTO tup.rapor_teslimat_gun SELECT isletme_id, is_gunu + 30, " +
            "teslim_edilen_adet, basarisiz_adet, alinan_bos_toplam, musteri_yok_adet, " +
            "adres_hatali_adet, odeme_reddi_adet, diger_adet, guncelleme_zamani " +
            "FROM tup.rapor_teslimat_gun",
            "TRUNCATE tup.rapor_teslimat_gun",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => sahne.SqlAsync(sql));
            Assert.Equal(PostgresErrorCodes.RaiseException, hata.SqlState);
        }
    }

    [Fact]
    public async Task Uyum_RebuildDeterministik_DriftKaydaYazilipOnarilir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        await DoluVeriKurAsync(sahne);
        var beklenen = Ozet(await sahne.ProjectionAsync());

        await sahne.SqlAsync($"SELECT tup.rapor_teslimat_gun_rebuild('{sahne.IsletmeId}')");
        Assert.Equal(beklenen, Ozet(await sahne.ProjectionAsync()));

        var temiz = await sahne.UyumlaAsync(onar: false);
        Assert.False(temiz.DriftVar);

        // Bir gunun sayisi bozulur, diger gunun satiri silinir.
        await sahne.SqlAsync("ALTER TABLE tup.rapor_teslimat_gun DISABLE TRIGGER USER");
        await sahne.SqlAsync(
            "UPDATE tup.rapor_teslimat_gun SET teslim_edilen_adet = teslim_edilen_adet + 5 " +
            "WHERE is_gunu = '2026-12-28'");
        await sahne.SqlAsync("DELETE FROM tup.rapor_teslimat_gun WHERE is_gunu = '2026-12-29'");
        await sahne.SqlAsync("ALTER TABLE tup.rapor_teslimat_gun ENABLE TRIGGER USER");

        // Onarim istenmeyen calisma farki yazar ama projection'a dokunmaz.
        var raporlanan = await sahne.UyumlaAsync(onar: false);
        Assert.True(raporlanan.DriftVar);
        Assert.False(raporlanan.Onarildi);
        Assert.Contains(
            raporlanan.Farklar, f => f is { Anahtar: "2026-12-28", Alan: "teslim_edilen_adet" });
        Assert.Contains(raporlanan.Farklar, f => f is { Anahtar: "2026-12-29", Alan: "satir" });
        Assert.NotEqual(beklenen, Ozet(await sahne.ProjectionAsync()));

        var onarilan = await sahne.UyumlaAsync(onar: true);
        Assert.True(onarilan.Onarildi);
        Assert.Equal(beklenen, Ozet(await sahne.ProjectionAsync()));

        await using var baglam = sahne.Delivery();
        var kayitlar = await baglam.RaporUyumlar.AsNoTracking()
            .OrderBy(kayit => kayit.CalismaZamani).ToListAsync();
        Assert.Equal([false, true, true], kayitlar.Select(kayit => kayit.DriftVar));
        Assert.Equal([false, false, true], kayitlar.Select(kayit => kayit.Onarildi));
    }

    [Fact]
    public async Task Migration_OncekiSurumdenYukseltme_GecmisTeslimatlariToplar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var hazirlik = await ortam.YeniTenantAsync(OncekiSurum);
        var sahne = await ortam.SahneKurAsync(hazirlik);

        // TBP-185: gecmis veriyi bugunku kod uretir ve olay tablosuna yazar.
        // Yalniz o tablo onceden kurulur; adim asagida tekrar uygulanir.
        await using (var baglanti = new NpgsqlConnection(sahne.Dize))
        {
            await baglanti.OpenAsync();
            foreach (var sql in TumAdimlar
                .Single(a => a.SurumId == DeliveryMigrationAdimlari.TeslimatOlaySurumu)
                .SqlKomutlari)
            {
                await using var komut = new NpgsqlCommand(sql, baglanti);
                await komut.ExecuteNonQueryAsync();
            }
        }

        await DoluVeriKurAsync(sahne);

        await new SqlTenantMigrationUygulayici(TumAdimlar).UygulaAsync(sahne.Dize, SonSurum);

        // Beklenen degerler DoluVeriKurAsync'in elle sayimidir.
        Assert.Equal(
            [
                (new DateOnly(2026, 12, 28), 1, 1, 2, 2, 0, 0, 0, Dun),
                (new DateOnly(2026, 12, 29), 1, 0, 3, 0, 0, 1, 0, Simdi),
            ],
            Ozet(await sahne.ProjectionAsync()));

        await using var baglam = sahne.Delivery();
        var indeksler = await baglam.Database.SqlQuery<string>(
            $"SELECT indexname::text AS \"Value\" FROM pg_indexes WHERE schemaname = 'tup'").ToListAsync();
        Assert.Contains("ix_teslimat_kapanis", indeksler);
        Assert.Contains("ix_deneme_kapanis", indeksler);
        Assert.Contains("ix_gorev_kapanis", indeksler);
    }

    // Ayni gunun satirini es zamanli kapanislar besler; uyum denetimi de
    // ayni anda kosar. Toplam kaybolmaz, kilit sirasi deadlock uretmez.
    [Fact]
    public async Task Projection_EszamanliKapanisVeUyum_ToplamKorunur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        var gorevler = new Guid[Sahne.SiparisSayisi];
        for (var i = 0; i < gorevler.Length; i++)
        {
            gorevler[i] = Guid.CreateVersion7();
            await sahne.YolaCikarAsync(i, gorevler[i], Dun);
        }

        var kapanislar = gorevler.Select(async gorev =>
        {
            await sahne.BasarisizBildirAsync(gorev, BasarisizlikNedeni.MusteriYok, Simdi);
            await sahne.TekrarDeneAsync(gorev, Simdi);
            await sahne.TeslimEtAsync(gorev, 1, Simdi);
        });
        var uyumlar = Enumerable.Range(0, 4).Select(async _ =>
        {
            for (var i = 0; i < 5; i++)
            {
                Assert.False((await sahne.UyumlaAsync(onar: false)).DriftVar);
            }
        });
        await Task.WhenAll(kapanislar.Concat(uyumlar));

        var satir = Assert.Single(await sahne.ProjectionAsync());
        Assert.Equal(gorevler.Length, satir.TeslimEdilenAdet);
        Assert.Equal(gorevler.Length, satir.AlinanBosToplam);
        Assert.Equal(gorevler.Length, satir.MusteriYokAdet);
    }

    // Satirlar ile kaynakVersiyon tek snapshot'tan okunur: yazici sayiyi
    // ve damgayi birlikte ilerletir, okuyan ikisini hep esit gormelidir.
    [Fact]
    public async Task Performans_EszamanliYazim_SatirVeDamgaAyniKesitten()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        var gorev = Guid.CreateVersion7();
        await sahne.YolaCikarAsync(0, gorev, Dun);
        await sahne.TeslimEtAsync(gorev, 0, Simdi);
        await sahne.SqlAsync("ALTER TABLE tup.rapor_teslimat_gun DISABLE TRIGGER USER");

        using var dur = new CancellationTokenSource();
        var yazici = Task.Run(async () =>
        {
            await using var yazan = new NpgsqlConnection(sahne.Dize);
            await yazan.OpenAsync();
            while (!dur.IsCancellationRequested)
            {
                await using var komut = new NpgsqlCommand(
                    "UPDATE tup.rapor_teslimat_gun SET " +
                    "teslim_edilen_adet = teslim_edilen_adet + 1, " +
                    "guncelleme_zamani = guncelleme_zamani + interval '1 second'", yazan);
                await komut.ExecuteNonQueryAsync();
            }
        });

        var uyarlayici = new TeslimatPerformansRaporUyarlayici(sahne.TenantBaglami);
        await using var okuyan = new NpgsqlConnection(sahne.Dize);
        await okuyan.OpenAsync();
        var gun = new DateOnly(2026, 12, 29);
        try
        {
            for (var i = 0; i < 500; i++)
            {
                var sonuc = await uyarlayici.GunlukListeAsync(okuyan, sahne.IsletmeId, gun, gun);
                Assert.Equal(
                    Simdi.AddSeconds(Assert.Single(sonuc.Satirlar).TeslimEdilenAdet - 1),
                    sonuc.KaynakVersiyon);
            }
        }
        finally
        {
            await dur.CancelAsync();
            await yazici;
        }
    }

    // Kurye raporu uc sahibi tek snapshot'tan okur: gorev ozeti
    // okunduktan sonra commit edilen deneme ve arac degisikligi ayni
    // rapora sizmaz, sonraki raporda gorunur.
    [Fact]
    public async Task KuryeDispatch_AradaCommit_UcKaynakAyniKesitten()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahne = await ortam.SahneKurAsync();
        var gorev = await sahne.GorevAcAsync(0, sahne.Kurye1, 0, 120m, Dun);
        await sahne.YolaCikarAsync(0, gorev, Dun);

        var araYazan = new OzetSonrasiYazan(
            new DispatchGorevOzetUyarlayici(sahne.TenantBaglami),
            async () =>
            {
                await sahne.BasarisizBildirAsync(gorev, BasarisizlikNedeni.MusteriYok, Simdi);
                await sahne.SqlAsync("UPDATE tup.arac SET kapasite_kg = 999");
            });
        var uretici = new KuryeDispatchRaporuUretici(
            TimeProvider.System,
            araYazan,
            new TeslimatPerformansRaporUyarlayici(sahne.TenantBaglami),
            new AracRaporUyarlayici(sahne.TenantBaglami));
        await using var okuyan = new NpgsqlConnection(sahne.Dize);
        await okuyan.OpenAsync();
        var gun = new DateOnly(2026, 12, 29);

        var ilk = await uretici.UretAsync(okuyan, sahne.IsletmeId, gun, gun);
        Assert.Equal(0, Assert.Single(ilk.Kuryeler).BasarisizDenemeAdet);
        Assert.Null(ilk.TeslimatKaynakVersiyonu);
        Assert.DoesNotContain(ilk.Araclar, arac => arac.KapasiteKg == 999m);

        var sonraki = await uretici.UretAsync(okuyan, sahne.IsletmeId, gun, gun);
        Assert.Equal(1, Assert.Single(sonraki.Kuryeler).BasarisizDenemeAdet);
        Assert.Equal(Simdi, sonraki.TeslimatKaynakVersiyonu);
        Assert.All(sonraki.Araclar, arac => Assert.Equal(999m, arac.KapasiteKg));
    }

    // Dun: Kurye1 bir basarisiz denemeden sonra teslim eder (2 bos),
    // Kurye2'nin bir gorevi iptal, digeri MUSTERI_YOK ile basarisiz olur.
    // Bugun: Kurye2 teslim eder (3 bos); Kurye1'in aktif gorevinde ilk
    // deneme ODEME_REDDI, ikinci deneme yolda. Bir gorev bekler.
    private static async Task DoluVeriKurAsync(Sahne sahne)
    {
        var teslimDun = await sahne.GorevAcAsync(1, sahne.Kurye1, 1, 80m, Dun);
        await sahne.YolaCikarAsync(1, teslimDun, Dun);
        await sahne.BasarisizBildirAsync(teslimDun, BasarisizlikNedeni.MusteriYok, Dun);
        await sahne.TekrarDeneAsync(teslimDun, Dun);
        await sahne.TeslimEtAsync(teslimDun, 2, Dun);
        await sahne.GorevKapatAsync(teslimDun, GorevDurumu.Tamamlandi, Dun);

        var iptal = await sahne.GorevAcAsync(2, sahne.Kurye2, 1, 60m, Dun);
        await sahne.GorevKapatAsync(iptal, GorevDurumu.Iptal, Dun);

        var basarisiz = await sahne.GorevAcAsync(4, sahne.Kurye2, 2, 40m, Dun);
        await sahne.YolaCikarAsync(4, basarisiz, Dun);
        await sahne.BasarisizBildirAsync(basarisiz, BasarisizlikNedeni.MusteriYok, Dun);
        await sahne.TeslimatiKapatAsync(basarisiz, Dun);
        await sahne.GorevKapatAsync(basarisiz, GorevDurumu.Basarisiz, Dun);

        var teslimBugun = await sahne.GorevAcAsync(5, sahne.Kurye2, 2, 30m, Dun);
        await sahne.YolaCikarAsync(5, teslimBugun, Dun);
        await sahne.TeslimEtAsync(teslimBugun, 3, Simdi);
        await sahne.GorevKapatAsync(teslimBugun, GorevDurumu.Tamamlandi, Simdi);

        await sahne.GorevAcAsync(3, null, 0, 0m, Dun);

        var aktif = await sahne.GorevAcAsync(0, sahne.Kurye1, 0, 120m, Dun);
        await sahne.YolaCikarAsync(0, aktif, Dun);
        await sahne.BasarisizBildirAsync(aktif, BasarisizlikNedeni.OdemeReddi, Simdi);
        await sahne.TekrarDeneAsync(aktif, Simdi);
    }

    private static List<(DateOnly, int, int, int, int, int, int, int, DateTimeOffset)> Ozet(
        IEnumerable<RaporTeslimatGun> satirlar) =>
        satirlar.Select(s => (
            s.IsGunu, s.TeslimEdilenAdet, s.BasarisizAdet, s.AlinanBosToplam,
            s.MusteriYokAdet, s.AdresHataliAdet, s.OdemeReddiAdet, s.DigerAdet,
            s.GuncellemeZamani)).ToList();

    private static void PerformansKontrol(
        JsonElement satir, string gun, int teslim, int basarisiz, int bos)
    {
        Assert.Equal(gun, satir.GetProperty("isGunu").GetString());
        Assert.Equal(teslim, satir.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(basarisiz, satir.GetProperty("basarisizAdet").GetInt32());
        Assert.Equal(bos, satir.GetProperty("alinanBosToplam").GetInt32());
    }

    private static void NedenKontrol(JsonElement satir, string gun, string neden, int adet)
    {
        Assert.Equal(gun, satir.GetProperty("isGunu").GetString());
        Assert.Equal(neden, satir.GetProperty("nedenKodu").GetString());
        Assert.Equal(adet, satir.GetProperty("adet").GetInt32());
    }

    private static void KuryeKontrol(
        JsonElement govde, Guid kurye, int atanmis, int tamamlanan, int iptal, int basarisiz, int deneme)
    {
        var satir = Assert.Single(
            Dizi(govde, "kuryeler"), k => k.GetProperty("kuryeId").GetGuid() == kurye);
        Assert.Equal(atanmis, satir.GetProperty("atanmisAdet").GetInt32());
        Assert.Equal(tamamlanan, satir.GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(iptal, satir.GetProperty("iptalAdet").GetInt32());
        Assert.Equal(basarisiz, satir.GetProperty("basarisizAdet").GetInt32());
        Assert.Equal(deneme, satir.GetProperty("basarisizDenemeAdet").GetInt32());
    }

    private static void AracKontrol(
        JsonElement satir, string plaka, decimal kapasite, bool aktif, int gorev, decimal gerekliKg)
    {
        Assert.Equal(plaka, satir.GetProperty("plaka").GetString());
        Assert.Equal(kapasite, satir.GetProperty("kapasiteKg").GetDecimal());
        Assert.Equal(aktif, satir.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(gorev, satir.GetProperty("aktifGorevAdedi").GetInt32());
        Assert.Equal(gerekliKg, satir.GetProperty("aktifGerekliKapasiteKg").GetDecimal());
    }

    private static void ZamanKontrol(DateTimeOffset beklenen, JsonElement alan) =>
        Assert.Equal(beklenen, alan.GetDateTimeOffset());

    private static List<JsonElement> Dizi(JsonElement govde, string ad) =>
        govde.GetProperty(ad).EnumerateArray().ToList();

    private static async Task<JsonElement> BasariliAsync(Ortam ortam, string yol, string belirtec)
    {
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("no-store", yanit.Headers.CacheControl?.ToString());
        return await GovdeAsync(yanit);
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit) =>
        await yanit.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<Ortam> OrtamOlusturAsync()
    {
        var masterDize = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var tenancy = PostgreSqlKonteyneri.BaglamOlustur(masterDize))
        {
            await tenancy.Database.MigrateAsync();
        }

        await using (var identity = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize))
        {
            await identity.Database.MigrateAsync();
        }

        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(masterDize);

        var hedef = new NpgsqlConnectionStringBuilder(masterDize);
        var fabrika = new TenantApiFabrikasi(
            masterDize,
            postgreSql.TenancyRuntimeBaglantiDizesi(masterDize),
            $"{hedef.Host}:{hedef.Port}",
            hedef.Password!,
            new AyarlanabilirSaat(Simdi));
        return new Ortam(postgreSql, masterDize, fabrika, fabrika.CreateClient());
    }

    private sealed class TenantApiFabrikasi(
        string masterBaglantiDizesi,
        string tenancyRuntimeDizesi,
        string izinliHedef,
        string tenantDbParolasi,
        AyarlanabilirSaat saat) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("ConnectionStrings:Master", masterBaglantiDizesi);
            builder.UseSetting("ConnectionStrings:TenancyRuntime", tenancyRuntimeDizesi);
            builder.UseSetting("TenantSecret:AllowedTarget", izinliHedef);
            builder.ConfigureTestServices(servisler =>
            {
                servisler.AddSingleton<TimeProvider>(saat);
                servisler.AddScoped<ITenantVeritabaniParolaOkuyucu>(_ => new SabitParolaOkuyucu(tenantDbParolasi));
            });
        }
    }

    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

    private sealed record TenantHazirligi(
        Guid TenantId, string TenantDize, DogrulanmisTenantBaglami TenantBaglami);

    // Gorev ozetini gercek uyarlayicidan okur; ilk okumanin ardindan
    // verilen yazmayi baska baglantida commit eder.
    private sealed class OzetSonrasiYazan(IDispatchGorevOzetSozlesmesi asil, Func<Task> yaz)
        : IDispatchGorevOzetSozlesmesi
    {
        private bool yazildi;

        public async Task<DispatchGorevOzeti> OzetAsync(
            DbConnection baglanti,
            Guid isletmeId,
            DateTimeOffset ilk,
            DateTimeOffset son,
            CancellationToken iptal = default)
        {
            var ozet = await asil.OzetAsync(baglanti, isletmeId, ilk, son, iptal);
            if (!yazildi)
            {
                yazildi = true;
                await yaz();
            }

            return ozet;
        }

        public Task<IReadOnlyDictionary<Guid, Guid>> GorevKuryeleriAsync(
            DbConnection baglanti,
            Guid isletmeId,
            IReadOnlyCollection<Guid> gorevIdler,
            CancellationToken iptal = default) =>
            asil.GorevKuryeleriAsync(baglanti, isletmeId, gorevIdler, iptal);
    }

    // Bir tenant'in siparis, kurye ve arac zemini; gorev ve teslimat
    // adimlari testin kendisinde kurulur.
    private sealed class Sahne(
        TenantHazirligi hazirlik, Guid isletmeId, Guid[] siparisler, (Guid Id, Guid LokasyonId)[] araclar)
    {
        public const int SiparisSayisi = 6;

        private readonly TeslimatSozlesmeUyarlayici teslimat = new(hazirlik.TenantBaglami);

        public string Dize => hazirlik.TenantDize;

        public DogrulanmisTenantBaglami TenantBaglami => hazirlik.TenantBaglami;

        public Guid IsletmeId => isletmeId;

        public Guid Kurye1 { get; } = Guid.CreateVersion7();

        public Guid Kurye2 { get; } = Guid.CreateVersion7();

        public DeliveryTenantVeritabaniBaglami Delivery() => new(
            new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>().UseNpgsql(Dize).Options,
            TenantBaglami);

        // Kurye verilmezse gorev Bekliyor'da kalir.
        public async Task<Guid> GorevAcAsync(
            int siparis, Guid? kurye, int arac, decimal kapasiteKg, DateTimeOffset zaman)
        {
            var gorev = TeslimatGorevi.BekleyenOlustur(isletmeId, siparisler[siparis], zaman);
            if (kurye is { } kuryeId)
            {
                gorev.Ata(kuryeId, araclar[arac].Id, araclar[arac].LokasyonId, kapasiteKg, zaman);
            }

            await using var orders = Orders();
            orders.TeslimatGorevleri.Add(gorev);
            await orders.SaveChangesAsync();
            return gorev.Id;
        }

        public async Task GorevKapatAsync(Guid gorevId, GorevDurumu durum, DateTimeOffset zaman)
        {
            await using var orders = Orders();
            var gorev = await orders.TeslimatGorevleri.SingleAsync(g => g.Id == gorevId);
            gorev.DurumDegistir(durum, zaman);
            await orders.SaveChangesAsync();
        }

        public Task BaslatVeYukleAsync(int siparis, Guid gorevId, DateTimeOffset zaman) =>
            TeslimatAdimiAsync(async (baglanti, islem) =>
            {
                var ozet = await teslimat.TeslimatiBaslatAsync(
                    baglanti, islem, isletmeId, siparisler[siparis], gorevId, zaman);
                await teslimat.YuklemeyiTamamlaAsync(baglanti, islem, isletmeId, ozet.Id, zaman);
            });

        public async Task YolaCikarAsync(int siparis, Guid gorevId, DateTimeOffset zaman)
        {
            await BaslatVeYukleAsync(siparis, gorevId, zaman);
            await TeslimatAdimiAsync((baglanti, islem) =>
                teslimat.YolaCikAsync(baglanti, islem, isletmeId, gorevId, zaman));
        }

        public Task TeslimEtAsync(Guid gorevId, int alinanBos, DateTimeOffset zaman) =>
            TeslimatAdimiAsync((baglanti, islem) =>
                teslimat.TeslimEtAsync(baglanti, islem, isletmeId, gorevId, alinanBos, null, zaman));

        public Task BasarisizBildirAsync(Guid gorevId, string neden, DateTimeOffset zaman) =>
            TeslimatAdimiAsync((baglanti, islem) =>
                teslimat.BasarisizBildirAsync(baglanti, islem, isletmeId, gorevId, neden, null, zaman));

        public Task TekrarDeneAsync(Guid gorevId, DateTimeOffset zaman) =>
            TeslimatAdimiAsync(async (baglanti, islem) =>
            {
                await teslimat.DenemeTekrarlaAsync(baglanti, islem, isletmeId, gorevId, zaman);
                await teslimat.YolaCikAsync(baglanti, islem, isletmeId, gorevId, zaman);
            });

        public Task TeslimatiKapatAsync(Guid gorevId, DateTimeOffset zaman) =>
            TeslimatAdimiAsync((baglanti, islem) =>
                teslimat.TeslimatiKapatAsync(baglanti, islem, isletmeId, gorevId, zaman));

        public Task IadeKapatAsync(Guid gorevId, DateTimeOffset zaman) =>
            TeslimatAdimiAsync((baglanti, islem) =>
                teslimat.IadeKapatAsync(baglanti, islem, isletmeId, gorevId, zaman));

        public async Task<List<RaporTeslimatGun>> ProjectionAsync()
        {
            await using var baglam = Delivery();
            return await baglam.RaporTeslimatGunler.AsNoTracking()
                .OrderBy(rapor => rapor.IsGunu).ToListAsync();
        }

        public async Task<TeslimatRaporUyumlastirici.UyumSonucu> UyumlaAsync(bool onar)
        {
            await using var baglam = Delivery();
            return await new TeslimatRaporUyumlastirici(baglam).UyumlaAsync(isletmeId, onar);
        }

        public async Task SqlAsync(string sql)
        {
            await using var baglanti = new NpgsqlConnection(Dize);
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(sql, baglanti);
            await komut.ExecuteNonQueryAsync();
        }

        private OrdersTenantVeritabaniBaglami Orders() => new(
            new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>().UseNpgsql(Dize).Options,
            TenantBaglami);

        private async Task TeslimatAdimiAsync(Func<NpgsqlConnection, NpgsqlTransaction, Task> adim)
        {
            await using var baglanti = new NpgsqlConnection(Dize);
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await adim(baglanti, islem);
            await islem.CommitAsync();
        }
    }

    private sealed class Ortam(
        PostgreSqlKonteyneri postgreSql,
        string masterDize,
        TenantApiFabrikasi fabrika,
        HttpClient istemci) : IAsyncDisposable
    {
        private TenantHazirligi? ilkTenant;

        public async Task<TenantHazirligi> YeniTenantAsync(string? hedefSurum = null)
        {
            var tenant = Tenant.Olustur();
            var tenantDize = await postgreSql.BosVeritabaniOlusturAsync();
            await new SqlTenantMigrationUygulayici(TumAdimlar)
                .UygulaAsync(tenantDize, hedefSurum ?? SonSurum);

            var parcali = new NpgsqlConnectionStringBuilder(tenantDize);
            var kayit = TenantVeritabani.Olustur(tenant.Id);
            kayit.BaglantiYaz(parcali.Host!, parcali.Port, parcali.Database!, "postgres");
            await using var master = PostgreSqlKonteyneri.BaglamOlustur(masterDize);
            master.Add(tenant);
            master.Add(kayit);
            await master.SaveChangesAsync();
            return new TenantHazirligi(
                tenant.Id, tenantDize, SentetikTenantBaglamiCozucu.Coz(tenant));
        }

        public async Task<string> KullaniciOturumuAcAsync(string kullaniciAdi, Guid? tenantId = null)
        {
            var id = tenantId ?? (await IlkTenantAsync()).TenantId;
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(Kullanici.Olustur(id, kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
            return await OturumAcAsync("/api/v1/oturumlar", kullaniciAdi);
        }

        public async Task OperatorEkleAsync(string kullaniciAdi)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(SaaSOperatoru.Olustur(kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public Task<string> OperatorOturumuAcAsync(string kullaniciAdi) =>
            OturumAcAsync("/api/v1/operator-oturumlar", kullaniciAdi);

        // Yalniz isletme kaydi: hicbir rapor kaynagi yok.
        public async Task IsletmeKurAsync()
        {
            var hazirlik = await IlkTenantAsync();
            await using var ops = Ops(hazirlik);
            ops.Isletmeler.Add(Isletme.Olustur("Bayii", Simdi));
            await ops.SaveChangesAsync();
        }

        // Siparisler, uc arac (arac 2 pasif) ve arac stok lokasyonlari;
        // hic gorev ve teslimat yok.
        public async Task<Sahne> SahneKurAsync(TenantHazirligi? hedef = null)
        {
            var hazirlik = hedef ?? await IlkTenantAsync();
            var dize = hazirlik.TenantDize;
            var tenantBaglami = hazirlik.TenantBaglami;

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
            var musteri = Musteri.Olustur(
                isletme.Id, MusteriTuru.Ticari, "Rapor Musterisi", null, null, Simdi);
            var urun = Urun.Olustur(isletme.Id, "12 kg Ev Tupu", UrunTuru.Tup, Simdi);
            var adres = MusteriAdresi.Olustur(
                isletme.Id, musteri.Id, "Merkez", "Merkez", "Ataturk Cad. No:1",
                "Merkez", "Istanbul", null, birincilMi: true, Simdi);

            await using (var ops = Ops(hazirlik))
            {
                ops.Isletmeler.Add(isletme);
                ops.Urunler.Add(urun);
                ops.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
                await ops.SaveChangesAsync();
            }

            await using (var customers = new CustomersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                customers.Musteriler.Add(musteri);
                customers.MusteriAdresleri.Add(adres);
                await customers.SaveChangesAsync();
            }

            await using (var pricing = new PricingTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<PricingTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                pricing.UrunFiyatKayitlari.Add(UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 500m, Simdi));
                await pricing.SaveChangesAsync();
            }

            await using (var cylinders = new CylindersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                cylinders.TupTurleri.Add(tupTuru);
                await cylinders.SaveChangesAsync();
            }

            var pasifArac = Arac.Olustur(isletme.Id, "34 AAA 002", 300m, Dun);
            pasifArac.Pasiflestir(Simdi);
            Arac[] araclar =
            [
                Arac.Olustur(isletme.Id, "34 AAA 001", 500m, Dun),
                pasifArac,
                Arac.Olustur(isletme.Id, "34 AAA 003", 200m, Simdi),
            ];
            await using (var fleet = new FleetTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                fleet.Araclar.AddRange(araclar);
                await fleet.SaveChangesAsync();
            }

            var musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            var aracLokasyonlari = araclar
                .Select(arac => StokLokasyon.AracIcinOlustur(isletme.Id, arac.Id, Simdi)).ToArray();
            await using (var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                envanter.StokLokasyonlar.Add(musteriLokasyon);
                envanter.StokLokasyonlar.AddRange(aracLokasyonlari);
                await envanter.SaveChangesAsync();
            }

            var siparisler = new Guid[Sahne.SiparisSayisi];
            await using (var orders = new OrdersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                var servis = new SiparisServisi(
                    orders, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici());
                for (var i = 0; i < siparisler.Length; i++)
                {
                    var siparis = await servis.OlusturAsync(
                        isletme.Id, musteri.Id, adres.Id, musteriLokasyon.Id,
                        [new SiparisServisi.SiparisKalemiGirdisi(urun.Id, tupTuru.Id, 1)],
                        $"tes-rapor-siparis-{i}", Dun);
                    siparisler[i] = siparis.Id;
                }
            }

            return new Sahne(
                hazirlik,
                isletme.Id,
                siparisler,
                araclar.Select((arac, i) => (arac.Id, aracLokasyonlari[i].Id)).ToArray());
        }

        public Task<HttpResponseMessage> IstekAsync(
            HttpMethod metod, string yol, string? belirtec = null)
        {
            var istek = new HttpRequestMessage(metod, yol);
            if (belirtec is not null)
            {
                istek.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
                    "Bearer", belirtec);
            }

            return istemci.SendAsync(istek);
        }

        public async ValueTask DisposeAsync()
        {
            istemci.Dispose();
            await fabrika.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }

        private async Task<TenantHazirligi> IlkTenantAsync() =>
            ilkTenant ??= await YeniTenantAsync();

        private async Task<string> OturumAcAsync(string yol, string kullaniciAdi)
        {
            using var yanit = await istemci.PostAsJsonAsync(yol, new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("accessToken").GetString()!;
        }

        private static TenantOperationsTenantVeritabaniBaglami Ops(TenantHazirligi hazirlik) => new(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(hazirlik.TenantDize).Options,
            hazirlik.TenantBaglami);
    }
}
