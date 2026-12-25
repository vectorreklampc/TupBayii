using System.Globalization;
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
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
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
// Rapor-ve-Bildirim sozlesmesi 2-4: teslimat performans/kanit raporu
// Delivery'nin domain-ici raporudur; kurye+dispatch+arac raporu
// Reporting'in anlik kompozisyonudur (Orders gorev ozeti + Fleet arac
// listesi). Damgalar, RAPOR_KAYNAK_YOK, yetki ve tenant izolasyonu
// uctan uca dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TeslimatRaporApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string PerformansYolu = "/api/v1/teslimat-raporlari/performans";
    private const string KuryeDispatchYolu = "/api/v1/teslimat-raporlari/kurye-dispatch";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Dun = Simdi.AddDays(-1);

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

    [Fact]
    public async Task Performans_DoluVeri_GunlukKirilimKanitVeNedenler()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor");
        await ortam.TeslimatFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get,
            $"{PerformansYolu}?baslangic={Dun:yyyy-MM-dd}&bitis={Simdi:yyyy-MM-dd}",
            belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("kaynakVersiyon").GetDateTimeOffset().ToString("O"));

        var satirlar = govde.GetProperty("satirlar").EnumerateArray().ToList();
        Assert.Equal(2, satirlar.Count);

        var dun = satirlar[0];
        Assert.Equal($"{Dun:yyyy-MM-dd}", dun.GetProperty("isGunu").GetString());
        Assert.Equal(0, dun.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(1, dun.GetProperty("basarisizAdet").GetInt32());
        Assert.Equal(0, dun.GetProperty("kanitliTeslimatAdet").GetInt32());
        Assert.Equal(0, dun.GetProperty("alinanBosToplam").GetInt32());

        // Bugun: 3 teslim edilen (2'si kanitli: 2 + 3 bos, biri
        // denemesiz), 0 basarisiz teslimat.
        var bugun = satirlar[1];
        Assert.Equal($"{Simdi:yyyy-MM-dd}", bugun.GetProperty("isGunu").GetString());
        Assert.Equal(3, bugun.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(0, bugun.GetProperty("basarisizAdet").GetInt32());
        Assert.Equal(2, bugun.GetProperty("kanitliTeslimatAdet").GetInt32());
        Assert.Equal(5, bugun.GetProperty("alinanBosToplam").GetInt32());

        // Neden kirilimi Basarisiz DENEME kapanisindan gelir: teslimat
        // Yolda'da kalan retry de gorunur.
        var nedenler = govde.GetProperty("nedenler").EnumerateArray().ToList();
        Assert.Equal(2, nedenler.Count);
        Assert.Equal($"{Dun:yyyy-MM-dd}", nedenler[0].GetProperty("isGunu").GetString());
        Assert.Equal("MUSTERI_YOK", nedenler[0].GetProperty("nedenKodu").GetString());
        Assert.Equal(1, nedenler[0].GetProperty("adet").GetInt32());
        Assert.Equal($"{Simdi:yyyy-MM-dd}", nedenler[1].GetProperty("isGunu").GetString());
        Assert.Equal("ODEME_REDDI", nedenler[1].GetProperty("nedenKodu").GetString());
        Assert.Equal(1, nedenler[1].GetProperty("adet").GetInt32());
    }

    [Fact]
    public async Task Performans_TekGunAraligi_YalnizOGunuDondurur()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.gun");
        await ortam.TeslimatFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get,
            $"{PerformansYolu}?baslangic={Dun:yyyy-MM-dd}&bitis={Dun:yyyy-MM-dd}",
            belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        var satir = Assert.Single(govde.GetProperty("satirlar").EnumerateArray().ToList());
        Assert.Equal(1, satir.GetProperty("basarisizAdet").GetInt32());
        var neden = Assert.Single(govde.GetProperty("nedenler").EnumerateArray().ToList());
        Assert.Equal("MUSTERI_YOK", neden.GetProperty("nedenKodu").GetString());
        // kaynakVersiyon aralik disindaki kayitlari da kapsar.
        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("kaynakVersiyon").GetDateTimeOffset().ToString("O"));
    }

    [Fact]
    public async Task Performans_GecersizAralik_Dogrulama400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.aralik");

        using var ters = await ortam.IstekAsync(
            HttpMethod.Get,
            $"{PerformansYolu}?baslangic={Simdi:yyyy-MM-dd}&bitis={Dun:yyyy-MM-dd}",
            belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, ters.StatusCode);

        using var uzun = await ortam.IstekAsync(
            HttpMethod.Get, $"{PerformansYolu}?baslangic=2026-01-01&bitis=2026-12-31", belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, uzun.StatusCode);

        using var bozuk = await ortam.IstekAsync(
            HttpMethod.Get, $"{PerformansYolu}?baslangic=bozuk&bitis={Simdi:yyyy-MM-dd}", belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, bozuk.StatusCode);
    }

    [Fact]
    public async Task KuryeDispatch_DoluVeri_KuryeAracVeKaynakDamgalari()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor");
        var fikstur = await ortam.TeslimatFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KuryeDispatchYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        var damgalar = govde.GetProperty("kaynakVersiyonlari");
        Assert.Equal(
            Simdi.ToString("O"),
            damgalar.GetProperty("dispatch").GetDateTimeOffset().ToString("O"));
        Assert.Equal(
            Simdi.ToString("O"),
            damgalar.GetProperty("filo").GetDateTimeOffset().ToString("O"));
        Assert.Equal(1, govde.GetProperty("bekleyenGorevAdedi").GetInt32());

        var kuryeler = govde.GetProperty("kuryeler").EnumerateArray().ToList();
        Assert.Equal(2, kuryeler.Count);
        var k1 = kuryeler.Single(k => k.GetProperty("kuryeId").GetString() == fikstur.Kurye1.ToString());
        Assert.Equal(1, k1.GetProperty("atanmisAdet").GetInt32());
        Assert.Equal(1, k1.GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(0, k1.GetProperty("iptalAdet").GetInt32());
        Assert.Equal(0, k1.GetProperty("basarisizAdet").GetInt32());
        var k2 = kuryeler.Single(k => k.GetProperty("kuryeId").GetString() == fikstur.Kurye2.ToString());
        Assert.Equal(0, k2.GetProperty("atanmisAdet").GetInt32());
        Assert.Equal(0, k2.GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(1, k2.GetProperty("iptalAdet").GetInt32());
        Assert.Equal(1, k2.GetProperty("basarisizAdet").GetInt32());

        var araclar = govde.GetProperty("araclar").EnumerateArray().ToList();
        Assert.Equal(3, araclar.Count);
        var a1 = araclar.Single(a => a.GetProperty("aracId").GetString() == fikstur.Arac1.ToString());
        Assert.Equal("34 AAA 001", a1.GetProperty("plaka").GetString());
        Assert.Equal(500m, a1.GetProperty("kapasiteKg").GetDecimal());
        Assert.True(a1.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(1, a1.GetProperty("aktifGorevAdedi").GetInt32());
        Assert.Equal(120m, a1.GetProperty("aktifGerekliKapasiteKg").GetDecimal());

        var a2 = araclar.Single(a => a.GetProperty("aracId").GetString() == fikstur.Arac2.ToString());
        Assert.False(a2.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(300m, a2.GetProperty("kapasiteKg").GetDecimal());
        Assert.Equal(0, a2.GetProperty("aktifGorevAdedi").GetInt32());

        // Gorevi hic olmayan arac da 0/0 ile listelenir.
        var a3 = araclar.Single(a => a.GetProperty("aracId").GetString() == fikstur.Arac3.ToString());
        Assert.True(a3.GetProperty("aktifMi").GetBoolean());
        Assert.Equal(0, a3.GetProperty("aktifGorevAdedi").GetInt32());
        Assert.Equal(0m, a3.GetProperty("aktifGerekliKapasiteKg").GetDecimal());
    }

    [Fact]
    public async Task KuryeDispatch_YalnizFiloVar_DispatchDamgasiNull()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("kurye.rapor.filo");
        await ortam.YalnizAracKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KuryeDispatchYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        var damgalar = govde.GetProperty("kaynakVersiyonlari");
        Assert.Equal(JsonValueKind.Null, damgalar.GetProperty("dispatch").ValueKind);
        Assert.Equal(
            Simdi.ToString("O"),
            damgalar.GetProperty("filo").GetDateTimeOffset().ToString("O"));
        Assert.Empty(govde.GetProperty("kuryeler").EnumerateArray());
        Assert.Single(govde.GetProperty("araclar").EnumerateArray());
    }

    [Theory]
    [InlineData(PerformansYolu + "?baslangic=2026-12-29&bitis=2026-12-29")]
    [InlineData(KuryeDispatchYolu)]
    public async Task Rapor_KaynakYok_RaporKaynakYok(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal("RAPOR_KAYNAK_YOK", govde.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData(PerformansYolu + "?baslangic=2026-12-29&bitis=2026-12-29")]
    [InlineData(KuryeDispatchYolu)]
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

    [Theory]
    [InlineData(PerformansYolu + "?baslangic=2026-12-28&bitis=2026-12-29")]
    [InlineData(KuryeDispatchYolu)]
    public async Task Rapor_CaprazTenant_SizintiYok(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.t1");
        await ortam.TeslimatFiksturuKurAsync();

        var (ikinciTenantId, _, _) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("tes.rapor.t2", ikinciTenantId);

        // Ikinci tenant'in teslimat/gorev/arac izi yok — kaynak
        // bulunamaz, birinci tenant'in satirlari sizmaz.
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, ikinciBelirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("RAPOR_KAYNAK_YOK", (await GovdeAsync(yanit)).GetProperty("code").GetString());

        using var ilk = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
        Assert.Equal(HttpStatusCode.OK, ilk.StatusCode);
    }

    private sealed record Fikstur(
        Guid Kurye1, Guid Kurye2, Guid Arac1, Guid Arac2, Guid Arac3);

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
        var saat = new AyarlanabilirSaat(Simdi);
        var fabrika = new TenantApiFabrikasi(
            masterDize,
            postgreSql.TenancyRuntimeBaglantiDizesi(masterDize),
            $"{hedef.Host}:{hedef.Port}",
            hedef.Password!,
            saat);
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

    private static void ParaKontrol(JsonElement para, decimal beklenen)
    {
        Assert.Equal("TRY", para.GetProperty("paraBirimi").GetString());
        Assert.Equal(
            beklenen.ToString("0.00", CultureInfo.InvariantCulture),
            para.GetProperty("tutar").GetString());
    }

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit) =>
        await yanit.Content.ReadFromJsonAsync<JsonElement>();

    private sealed class Ortam(
        PostgreSqlKonteyneri postgreSql,
        string masterDize,
        TenantApiFabrikasi fabrika,
        HttpClient istemci) : IAsyncDisposable
    {
        private sealed record TenantHazirligi(
            Guid TenantId, string TenantDize, DogrulanmisTenantBaglami TenantBaglami);

        private TenantHazirligi? _hazirlik;

        private async Task<TenantHazirligi> TenantHazirlaAsync()
        {
            if (_hazirlik is not null)
            {
                return _hazirlik;
            }

            var tenant = Tenant.Olustur();
            var tenantDize = await postgreSql.BosVeritabaniOlusturAsync();
            await new SqlTenantMigrationUygulayici(TumAdimlar)
                .UygulaAsync(tenantDize, TumAdimlar.MaxBy(a => a.SurumId)!.SurumId);

            var parcali = new NpgsqlConnectionStringBuilder(tenantDize);
            var kayit = TenantVeritabani.Olustur(tenant.Id);
            kayit.BaglantiYaz(parcali.Host!, parcali.Port, parcali.Database!, "postgres");
            await using (var master = PostgreSqlKonteyneri.BaglamOlustur(masterDize))
            {
                master.Add(tenant);
                master.Add(kayit);
                await master.SaveChangesAsync();
            }

            _hazirlik = new TenantHazirligi(
                tenant.Id, tenantDize, SentetikTenantBaglamiCozucu.Coz(tenant));
            return _hazirlik;
        }

        public async Task<(Guid TenantId, string TenantDize, DogrulanmisTenantBaglami Baglam)>
            IkinciTenantKurAsync()
        {
            var tenant = Tenant.Olustur();
            var tenantDize = await postgreSql.BosVeritabaniOlusturAsync();
            await new SqlTenantMigrationUygulayici(TumAdimlar)
                .UygulaAsync(tenantDize, TumAdimlar.MaxBy(a => a.SurumId)!.SurumId);

            var parcali = new NpgsqlConnectionStringBuilder(tenantDize);
            var kayit = TenantVeritabani.Olustur(tenant.Id);
            kayit.BaglantiYaz(parcali.Host!, parcali.Port, parcali.Database!, "postgres");
            await using var master = PostgreSqlKonteyneri.BaglamOlustur(masterDize);
            master.Add(tenant);
            master.Add(kayit);
            await master.SaveChangesAsync();
            var baglam = SentetikTenantBaglamiCozucu.Coz(tenant);
            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(tenantDize).Options,
                baglam))
            {
                ops.Isletmeler.Add(Isletme.Olustur("Ikinci Bayii", Simdi));
                await ops.SaveChangesAsync();
            }

            return (tenant.Id, tenantDize, baglam);
        }

        public async Task<string> KullaniciOturumuAcAsync(string kullaniciAdi, Guid? tenantId = null)
        {
            var id = tenantId ?? (await TenantHazirlaAsync()).TenantId;
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(Kullanici.Olustur(id, kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();

            using var yanit = await istemci.PostAsJsonAsync(
                "/api/v1/oturumlar", new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("accessToken").GetString()!;
        }

        public async Task OperatorEkleAsync(string kullaniciAdi)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(SaaSOperatoru.Olustur(kullaniciAdi, Parola));
            await baglam.SaveChangesAsync();
        }

        public async Task<string> OperatorOturumuAcAsync(string kullaniciAdi)
        {
            using var yanit = await istemci.PostAsJsonAsync(
                "/api/v1/operator-oturumlar", new { kullaniciAdi, parola = Parola });
            Assert.Equal(HttpStatusCode.Created, yanit.StatusCode);
            return (await GovdeAsync(yanit)).GetProperty("accessToken").GetString()!;
        }

        public async Task<Guid> IsletmeKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletme = Isletme.Olustur("Bayii", Simdi);
            await using var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(hazirlik.TenantDize).Options,
                hazirlik.TenantBaglami);
            ops.Isletmeler.Add(isletme);
            await ops.SaveChangesAsync();
            return isletme.Id;
        }

        // Yalniz filo fiksturu: isletme + tek aktif arac, hic gorev yok.
        public async Task YalnizAracKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletmeId = await IsletmeKurAsync();
            await using var fleet = new FleetTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                    .UseNpgsql(hazirlik.TenantDize).Options,
                hazirlik.TenantBaglami);
            fleet.Araclar.Add(Arac.Olustur(isletmeId, "34 BBB 001", 400m, Simdi));
            await fleet.SaveChangesAsync();
        }

        // Teslimat + dispatch fiksturu. Teslimatlar: A,B bugun TeslimEdildi
        // (kanit 2 ve 3 bos), C bugun TeslimEdildi (denemesiz), D dun
        // Basarisiz (MUSTERI_YOK), E Yolda (1. deneme bugun ODEME_REDDI,
        // 2. deneme Acik). Gorevler: g1 Atandi (K1, arac1, 120 kg), g2
        // Tamamlandi (K1, arac2), g3 Iptal (K2, arac2), g4 Bekliyor, g5
        // Basarisiz (K2, arac3). arac2 pasif.
        public async Task<Fikstur> TeslimatFiksturuKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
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

            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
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

            var arac1 = Arac.Olustur(isletme.Id, "34 AAA 001", 500m, Dun);
            var arac2 = Arac.Olustur(isletme.Id, "34 AAA 002", 300m, Dun);
            arac2.Pasiflestir(Simdi);
            var arac3 = Arac.Olustur(isletme.Id, "34 AAA 003", 200m, Simdi);
            await using (var fleet = new FleetTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                fleet.Araclar.AddRange(arac1, arac2, arac3);
                await fleet.SaveChangesAsync();
            }

            var musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            var lokasyon1 = StokLokasyon.AracIcinOlustur(isletme.Id, arac1.Id, Simdi);
            var lokasyon2 = StokLokasyon.AracIcinOlustur(isletme.Id, arac2.Id, Simdi);
            var lokasyon3 = StokLokasyon.AracIcinOlustur(isletme.Id, arac3.Id, Simdi);
            await using (var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                envanter.StokLokasyonlar.AddRange(musteriLokasyon, lokasyon1, lokasyon2, lokasyon3);
                await envanter.SaveChangesAsync();
            }

            var kurye1 = Guid.CreateVersion7();
            var kurye2 = Guid.CreateVersion7();
            var siparisler = new Guid[5];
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

                // Aktif kisitlar (kurye/arac basina tek aktif gorev)
                // nedeniyle terminal gorevler once kapatilir, g1 en son
                // atanir.
                var g2 = TeslimatGorevi.BekleyenOlustur(isletme.Id, siparisler[1], Dun);
                g2.Ata(kurye1, arac2.Id, lokasyon2.Id, 80m, Dun);
                orders.TeslimatGorevleri.Add(g2);
                await orders.SaveChangesAsync();
                g2.DurumDegistir(GorevDurumu.Tamamlandi, Dun);
                await orders.SaveChangesAsync();

                var g3 = TeslimatGorevi.BekleyenOlustur(isletme.Id, siparisler[2], Dun);
                g3.Ata(kurye2, arac2.Id, lokasyon2.Id, 60m, Dun);
                orders.TeslimatGorevleri.Add(g3);
                await orders.SaveChangesAsync();
                g3.DurumDegistir(GorevDurumu.Iptal, Dun);
                await orders.SaveChangesAsync();

                var g5 = TeslimatGorevi.BekleyenOlustur(isletme.Id, siparisler[4], Dun);
                g5.Ata(kurye2, arac3.Id, lokasyon3.Id, 40m, Dun);
                orders.TeslimatGorevleri.Add(g5);
                await orders.SaveChangesAsync();
                g5.DurumDegistir(GorevDurumu.Basarisiz, Dun);
                await orders.SaveChangesAsync();

                var g4 = TeslimatGorevi.BekleyenOlustur(isletme.Id, siparisler[3], Dun);
                orders.TeslimatGorevleri.Add(g4);
                var g1 = TeslimatGorevi.BekleyenOlustur(isletme.Id, siparisler[0], Dun);
                g1.Ata(kurye1, arac1.Id, lokasyon1.Id, 120m, Simdi);
                orders.TeslimatGorevleri.Add(g1);
                await orders.SaveChangesAsync();
            }

            await using (var delivery = new DeliveryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                static Teslimat YoldaOlustur(Guid isletmeId, Guid siparisId)
                {
                    var teslimat = Teslimat.PlanlandiOlustur(
                        isletmeId, siparisId, Guid.CreateVersion7(), Dun);
                    teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, Dun);
                    teslimat.DurumDegistir(TeslimatDurumu.Yolda, Dun);
                    return teslimat;
                }

                foreach (var (siparisIndeksi, alinanBos) in new[] { (0, (int?)2), (1, 3), (2, null) })
                {
                    var teslim = YoldaOlustur(isletme.Id, siparisler[siparisIndeksi]);
                    if (alinanBos is not null)
                    {
                        var deneme = teslim.DenemeAc(Dun);
                        deneme.DurumDegistir(DenemeDurumu.Yolda, Dun);
                        deneme.TeslimEt(Simdi, alinanBos.Value, null);
                    }

                    teslim.DurumDegistir(TeslimatDurumu.TeslimEdildi, Simdi);
                    delivery.Teslimatlar.Add(teslim);
                }

                var basarisiz = YoldaOlustur(isletme.Id, siparisler[3]);
                var basarisizDeneme = basarisiz.DenemeAc(Dun);
                basarisizDeneme.DurumDegistir(DenemeDurumu.Yolda, Dun);
                basarisizDeneme.BasarisizBildir(BasarisizlikNedeni.MusteriYok, null, Dun);
                basarisiz.DurumDegistir(TeslimatDurumu.Basarisiz, Dun);
                delivery.Teslimatlar.Add(basarisiz);

                var yolda = YoldaOlustur(isletme.Id, siparisler[4]);
                var ilk = yolda.DenemeAc(Dun);
                ilk.DurumDegistir(DenemeDurumu.Yolda, Dun);
                ilk.BasarisizBildir(BasarisizlikNedeni.OdemeReddi, null, Simdi);
                yolda.DenemeAc(Simdi);
                delivery.Teslimatlar.Add(yolda);
                await delivery.SaveChangesAsync();
            }

            return new Fikstur(kurye1, kurye2, arac1.Id, arac2.Id, arac3.Id);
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
        }
    }
}
