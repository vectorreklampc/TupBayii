using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-180 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-4:
// YoneticiDashboardUclari gercek tenant DB'ye karsi uctan uca
// dogrulanir — Reporting'in anlik kompozisyonu dort sahip domain
// query contract'indan beslenir; her kart uretilmeZamani, finans
// karti ayrica kaynakVersiyon tasir (sozlesme 4).
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class YoneticiDashboardApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string DashboardYolu = "/api/v1/yonetici-dashboard";
    private const string OperatorOturumYolu = "/api/v1/operator-oturumlar";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Gun = DateOnly.FromDateTime(Simdi.UtcDateTime);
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

    [Fact]
    public async Task Getir_DoluVeri_DortKartVeDamgalar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("yonetici.dashboard");
        await ortam.DashboardFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        Assert.Equal(Gun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), govde.GetProperty("gun").GetString());

        // Satis: bugun 2 tamamlanan (120 + 80) + 1 iptal; dunyaki
        // tamamlanan ve taslak disarida kalir.
        var satis = govde.GetProperty("satis");
        Assert.Equal(2, satis.GetProperty("tamamlananAdet").GetInt32());
        ParaKontrol(satis.GetProperty("tamamlananTutar"), 200m);
        Assert.Equal(1, satis.GetProperty("iptalAdet").GetInt32());
        Assert.Equal(Simdi, satis.GetProperty("uretilmeZamani").GetDateTimeOffset());

        // Stok: depoya 5 dolu kabul, araca 3 dolu tasima → 2+3 dolu,
        // bos yok.
        var stok = govde.GetProperty("stok");
        Assert.Equal(5, stok.GetProperty("doluAdet").GetInt32());
        Assert.Equal(0, stok.GetProperty("bosAdet").GetInt32());
        Assert.Equal(Simdi, stok.GetProperty("uretilmeZamani").GetDateTimeOffset());

        // Finans: acilis 100 + nakit tahsilat 40 → NakitGiris 140;
        // cari: 250 Borc - 40 Alacak = 210 net. kaynakVersiyon
        // projection damgasidir — null olamaz.
        var finans = govde.GetProperty("finans");
        Assert.Equal(Gun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), finans.GetProperty("sonIsGunu").GetString());
        ParaKontrol(finans.GetProperty("nakitGiris"), 140m);
        ParaKontrol(finans.GetProperty("cariNetBakiye"), 210m);
        Assert.Equal(1, finans.GetProperty("cariMusteriSayisi").GetInt32());
        Assert.Equal(Simdi, finans.GetProperty("uretilmeZamani").GetDateTimeOffset());
        Assert.NotEqual(
            JsonValueKind.Null,
            finans.GetProperty("kaynakVersiyon").ValueKind);

        // Teslimat: 1 planlandi + 1 yolda; bugun 1 teslim edildi,
        // dunyaki basarisiz gun-ici sayima girmez.
        var teslimat = govde.GetProperty("teslimat");
        Assert.Equal(1, teslimat.GetProperty("bekleyenAdet").GetInt32());
        Assert.Equal(0, teslimat.GetProperty("yuklenenAdet").GetInt32());
        Assert.Equal(1, teslimat.GetProperty("yoldaAdet").GetInt32());
        Assert.Equal(1, teslimat.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(0, teslimat.GetProperty("basarisizAdet").GetInt32());
        Assert.Equal(Simdi, teslimat.GetProperty("uretilmeZamani").GetDateTimeOffset());
    }

    // Gun Europe/Istanbul gunudur (rapor sozlesmesi 3.1): sinirdaki satis
    // ve teslimat raporlarla ayni gune duser.
    [Theory]
    [InlineData(-1, 2, 0)]
    [InlineData(0, 3, 1)]
    public async Task Getir_GeceYarisiSiniri_IstanbulGunuEsastir(
        int saniye, int beklenenSatis, int beklenenBasarisiz)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("yonetici.gece");
        await ortam.DashboardFiksturuKurAsync(GeceYarisi.AddSeconds(saniye));

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(beklenenSatis, govde.GetProperty("satis").GetProperty("tamamlananAdet").GetInt32());
        var teslimat = govde.GetProperty("teslimat");
        Assert.Equal(1, teslimat.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(beklenenBasarisiz, teslimat.GetProperty("basarisizAdet").GetInt32());

        // Ayni gunun performans raporu dashboard ile ayni sayilari verir.
        using var raporYanit = await ortam.IstekAsync(
            HttpMethod.Get,
            "/api/v1/teslimat-raporlari/performans?baslangic=2026-12-29&bitis=2026-12-29",
            belirtec);
        Assert.Equal(HttpStatusCode.OK, raporYanit.StatusCode);
        var satir = Assert.Single(
            (await GovdeAsync(raporYanit)).GetProperty("satirlar").EnumerateArray().ToList());
        Assert.Equal(1, satir.GetProperty("teslimEdilenAdet").GetInt32());
        Assert.Equal(beklenenBasarisiz, satir.GetProperty("basarisizAdet").GetInt32());
    }

    [Fact]
    public async Task Getir_IstanbuldaGunDondu_YeniGunSifirdanBaslar()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.DashboardFiksturuKurAsync();
        // 29 Aralik 21:30 UTC: Istanbul'da 30 Aralik 00:30.
        ortam.SaatiIlerlet(TimeSpan.FromHours(9.5));
        var belirtec = await ortam.KullaniciOturumuAcAsync("yonetici.yenigun");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal("2026-12-30", govde.GetProperty("gun").GetString());
        Assert.Equal(0, govde.GetProperty("satis").GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(0, govde.GetProperty("satis").GetProperty("iptalAdet").GetInt32());
        var teslimat = govde.GetProperty("teslimat");
        Assert.Equal(0, teslimat.GetProperty("teslimEdilenAdet").GetInt32());
        // Acik teslimatlar gunden bagimsiz anlik sayimdir.
        Assert.Equal(1, teslimat.GetProperty("bekleyenAdet").GetInt32());
        Assert.Equal(1, teslimat.GetProperty("yoldaAdet").GetInt32());
    }

    [Fact]
    public async Task Getir_BosVeri_SifirKartlarVeNullDamgalar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("yonetici.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(0, govde.GetProperty("satis").GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(0, govde.GetProperty("stok").GetProperty("doluAdet").GetInt32());
        var finans = govde.GetProperty("finans");
        Assert.Equal(JsonValueKind.Null, finans.GetProperty("sonIsGunu").ValueKind);
        Assert.Equal(JsonValueKind.Null, finans.GetProperty("kaynakVersiyon").ValueKind);
        ParaKontrol(finans.GetProperty("cariNetBakiye"), 0m);
        Assert.Equal(0, govde.GetProperty("teslimat").GetProperty("bekleyenAdet").GetInt32());
    }

    [Fact]
    public async Task Getir_Beltecsiz_401VeOperatorBelteci_403()
    {
        await using var ortam = await OrtamOlusturAsync();

        using var beltecsiz = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, null);
        Assert.Equal(HttpStatusCode.Unauthorized, beltecsiz.StatusCode);

        await ortam.OperatorEkleAsync("dashboard.operator");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("dashboard.operator");
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, operatorBelirtec);
        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
    }

    [Fact]
    public async Task Getir_BaskaTenantVerisi_Sayilmaz()
    {
        // Tenant izolasyonu (INV-TEN-001/004): fikstur yalniz ilk
        // tenant'in DB'sine yazilir; ikinci tenant'in dashboard'u
        // sifir kalmalidir.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("yonetici.ilk");
        await ortam.DashboardFiksturuKurAsync();

        var (ikinciTenantId, ikinciDize, ikinciBaglam) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("yonetici.ikinci", ikinciTenantId);
        await IkinciTenantIsletmeKurAsync(ikinciDize, ikinciBaglam);

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, DashboardYolu, ikinciBelirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(0, govde.GetProperty("satis").GetProperty("tamamlananAdet").GetInt32());
        Assert.Equal(0, govde.GetProperty("stok").GetProperty("doluAdet").GetInt32());
        Assert.Equal(0, govde.GetProperty("teslimat").GetProperty("bekleyenAdet").GetInt32());
    }

    private static async Task IkinciTenantIsletmeKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        await using var ops = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami);
        ops.Isletmeler.Add(Isletme.Olustur("Ikinci Bayii", Simdi));
        await ops.SaveChangesAsync();
    }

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
        return new Ortam(postgreSql, masterDize, fabrika, fabrika.CreateClient(), saat);
    }

    private static void ParaKontrol(JsonElement para, decimal beklenen)
    {
        Assert.Equal("TRY", para.GetProperty("paraBirimi").GetString());
        Assert.Equal(
            beklenen.ToString("0.00", CultureInfo.InvariantCulture),
            para.GetProperty("tutar").GetString());
    }


    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit)
    {
        Assert.Equal("application/json", yanit.Content.Headers.ContentType?.MediaType);
        using var belge = JsonDocument.Parse(await yanit.Content.ReadAsStringAsync());
        return belge.RootElement.Clone();
    }

    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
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

    private sealed class Ortam(
        PostgreSqlKonteyneri postgreSql,
        string masterDize,
        TenantApiFabrikasi fabrika,
        HttpClient istemci,
        AyarlanabilirSaat saat) : IAsyncDisposable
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

        public void SaatiIlerlet(TimeSpan sure) => saat.Ilerlet(sure);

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
            return (tenant.Id, tenantDize, SentetikTenantBaglamiCozucu.Coz(tenant));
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
                OperatorOturumYolu, new { kullaniciAdi, parola = Parola });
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

        // Dashboard fiksturu: isletme + sube + ayarlar, kasa acilisi +
        // nakit tahsilat (RaporKasaGun trigger), cari borc posting
        // (RaporCariBakiye trigger), depo/arac lokasyonunda dolu stok,
        // gun-ici ve gun-disi satislar, farkli durumlarda teslimatlar.
        // oncekiKapanis: gun-disi satis ve teslimatin kapanis ani.
        public async Task DashboardFiksturuKurAsync(DateTimeOffset? oncekiKapanis = null)
        {
            var gunDisi = oncekiKapanis ?? Dun;
            var hazirlik = await TenantHazirlaAsync();
            var dize = hazirlik.TenantDize;
            var tenantBaglami = hazirlik.TenantBaglami;

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
            var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
            var musteri = Musteri.Olustur(
                isletme.Id, MusteriTuru.Ticari, "Dashboard Musterisi", null, null, Simdi);
            var urun = Urun.Olustur(isletme.Id, "12 kg Ev Tupu", UrunTuru.Tup, Simdi);
            var adres = MusteriAdresi.Olustur(
                isletme.Id, musteri.Id, "Merkez", "Merkez", "Ataturk Cad. No:1",
                "Merkez", "Istanbul", null, birincilMi: true, Simdi);

            var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                ops.Isletmeler.Add(isletme);
                ops.Subeler.Add(sube);
                ops.Depolar.Add(depo);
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

            // Kasa acilisi + nakit tahsilat → kasa_hareket trigger'i
            // RaporKasaGun'u, cari_hareket trigger'i RaporCariBakiye'yi
            // besler (KasaSahnesiKurAsync kalibi).
            await using var accBaglam = new AccountingTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami);
            var kasaServisi = new KasaServisi(accBaglam);
            var kasa = await kasaServisi.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
            var vardiya = await kasaServisi.KasaAcisAsync(
                isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-dash", Simdi);

            await using (var baglanti = new NpgsqlConnection(dize))
            {
                await baglanti.OpenAsync();
                await using var islem = await baglanti.BeginTransactionAsync();
                var cari = new CariSatisPostingSozlesmeUyarlayici(tenantBaglami);
                await cari.SatisPostingYazAsync(
                    baglanti, islem, isletme.Id, musteri.Id, Guid.CreateVersion7(),
                    "SAT-CR-1", 250m, [], krediLimitAsimiReddedilir: false, Simdi);
                var tahsilat = new MusteriTahsilatSozlesmeUyarlayici(
                    tenantBaglami, new BelgeNumaraSozlesmeUyarlayici());
                await tahsilat.TahsilatYazAsync(
                    baglanti, islem, isletme.Id, musteri.Id, kasa.Id, 40m, "Nakit",
                    Guid.CreateVersion7(), "tahsilat-dash-1", Simdi);
                await islem.CommitAsync();
            }

            // Stok: depoya 5 dolu kabul, 3'u araca tasinir. musteriLokasyon
            // siparis zincirinin musteri_lokasyon_id FK'sini besler.
            StokLokasyon? musteriLokasyon = null;
            await using (var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                var depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
                var arac = StokLokasyon.AracIcinOlustur(isletme.Id, Guid.CreateVersion7(), Simdi);
                musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
                envanter.StokLokasyonlar.AddRange(depoLokasyon, arac, musteriLokasyon);
                await envanter.SaveChangesAsync();
                var yazici = new StokHareketYazici(envanter);
                await yazici.YazAsync(
                    isletme.Id, tupTuru.Id, HareketTuru.TedariktenDoluKabul,
                    null, null, depoLokasyon.Id, StokDurumu.Dolu, 5, "dash-kabul-1");
                await yazici.YazAsync(
                    isletme.Id, tupTuru.Id, HareketTuru.DepodanAraca,
                    depoLokasyon.Id, StokDurumu.Dolu, arac.Id, StokDurumu.Dolu, 3, "dash-tasima-1");
                await envanter.SaveChangesAsync();
            }

            // Satislar: bugun 2 tamamlanan + 1 iptal; dune ait
            // tamamlanan ve acik taslak sayima girmez.
            await using (var sales = new SalesTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                // satis insert'i yalniz Taslak durumuyla kabul edilir;
                // gecisler ayni tx disinda ayri SaveChanges ile uygulanir.
                var bugun1 = TaslakSatis(isletme.Id, musteri.Id, tupTuru.Id, 120m, Simdi);
                var bugun2 = TaslakSatis(isletme.Id, musteri.Id, tupTuru.Id, 80m, Simdi);
                var dunlu = TaslakSatis(isletme.Id, musteri.Id, tupTuru.Id, 60m, Dun.AddHours(-1));
                var iptal = TaslakSatis(isletme.Id, musteri.Id, tupTuru.Id, 30m, Simdi);
                sales.Satislar.AddRange(bugun1, bugun2, dunlu, iptal);
                sales.Satislar.Add(Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, "dash-taslak-1", "ozet", Simdi));
                await sales.SaveChangesAsync();

                bugun1.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                bugun2.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                dunlu.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), gunDisi);
                iptal.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                iptal.IptalEt(Simdi);
                await sales.SaveChangesAsync();
            }

            // Teslimatlar: 1 Planlandi, 1 Yolda, 1 bugun TeslimEdildi,
            // 1 dun Basarisiz (gun-ici sayimin disinda). teslimat'in tek
            // fiziksel FK'si siparis — siparis servis zinciriyle kurulur.
            Guid[] siparisler;
            await using (var orders = new OrdersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                var servis = new SiparisServisi(
                    orders, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici());
                siparisler = new Guid[4];
                for (var i = 0; i < 4; i++)
                {
                    var siparis = await servis.OlusturAsync(
                        isletme.Id, musteri.Id, adres.Id, musteriLokasyon!.Id,
                        [new SiparisServisi.SiparisKalemiGirdisi(urun.Id, tupTuru.Id, 1)],
                        $"dash-siparis-{i}", Simdi);
                    siparisler[i] = siparis.Id;
                }
            }

            await using (var delivery = new DeliveryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                delivery.Teslimatlar.Add(Teslimat.PlanlandiOlustur(
                    isletme.Id, siparisler[0], Guid.CreateVersion7(), Simdi));

                var yolda = Teslimat.PlanlandiOlustur(
                    isletme.Id, siparisler[1], Guid.CreateVersion7(), Simdi);
                yolda.DurumDegistir(TeslimatDurumu.Yuklendi, Simdi);
                yolda.DurumDegistir(TeslimatDurumu.Yolda, Simdi);
                delivery.Teslimatlar.Add(yolda);

                var teslim = Teslimat.PlanlandiOlustur(
                    isletme.Id, siparisler[2], Guid.CreateVersion7(), Dun);
                teslim.DurumDegistir(TeslimatDurumu.Yuklendi, Dun);
                teslim.DurumDegistir(TeslimatDurumu.Yolda, Dun);
                teslim.DurumDegistir(TeslimatDurumu.TeslimEdildi, Simdi);
                delivery.Teslimatlar.Add(teslim);

                var basarisiz = Teslimat.PlanlandiOlustur(
                    isletme.Id, siparisler[3], Guid.CreateVersion7(), Dun);
                basarisiz.DurumDegistir(TeslimatDurumu.Yuklendi, Dun);
                basarisiz.DurumDegistir(TeslimatDurumu.Yolda, Dun);
                basarisiz.DurumDegistir(TeslimatDurumu.Basarisiz, gunDisi);
                delivery.Teslimatlar.Add(basarisiz);
                await delivery.SaveChangesAsync();
            }
        }

        private static Satis TaslakSatis(
            Guid isletmeId, Guid musteriId, Guid tupTuruId, decimal tutar, DateTimeOffset simdi)
        {
            var satis = Satis.TaslakOlustur(
                isletmeId, musteriId, $"dash-satis-{Guid.NewGuid():N}", "ozet", simdi);
            satis.KalemEkle(tupTuruId, 1, 0, tutar, 0m);
            satis.OdemeEkle(OdemeTuru.Nakit, tutar);
            return satis;
        }

        public async Task<HttpResponseMessage> IstekAsync(
            HttpMethod yontem, string yol, string? belirtec, object? govde = null)
        {
            using var istek = new HttpRequestMessage(yontem, yol);
            if (belirtec is not null)
            {
                istek.Headers.Authorization = new AuthenticationHeaderValue("Bearer", belirtec);
            }

            if (govde is not null)
            {
                istek.Content = JsonContent.Create(govde);
            }

            return await istemci.SendAsync(istek);
        }

        public async ValueTask DisposeAsync()
        {
            istemci.Dispose();
            await fabrika.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }
    }
}
