using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using Xunit;
using HareketTuru = TupBayiProje.Moduller.Cylinders.Sozlesmeler.HareketTuru;

namespace TupBayiProje.EntegrasyonTests;

// TBP-182 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-4: tup+arac
// stok raporu Reporting'in anlik kompozisyonudur — lokasyon detayli
// stok satirlari Inventory'nin ledger-turevli StokBakiye
// projection'indan, emanet ozeti Cylinders Aktif emanet kayitlarindan
// beslenir; damgalar, RAPOR_KAYNAK_YOK ve tenant izolasyonu uctan uca
// dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class EnvanterRaporApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string RaporYolu = "/api/v1/envanter-raporlari/tup-arac";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Once = Simdi.AddHours(-2);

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
    public async Task TupArac_DoluVeri_LokasyonEmanetVeDamgalar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("env.rapor");
        var fikstur = await ortam.EnvanterFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, RaporYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        // kaynakVersiyon = projection'in son kaynak damgasi (son hareket
        // Simdi'de yazildi).
        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("kaynakVersiyon").GetDateTimeOffset().ToString("O"));

        var lokasyonlar = govde.GetProperty("lokasyonlar").EnumerateArray().ToList();
        Assert.Equal(4, lokasyonlar.Count);

        var depo = lokasyonlar.Single(s =>
            s.GetProperty("lokasyonTuru").GetString() == "Depo");
        Assert.Equal(fikstur.DepoLokasyonId.ToString(), depo.GetProperty("lokasyonId").GetString());
        Assert.Equal(fikstur.DepoId.ToString(), depo.GetProperty("depoId").GetString());
        Assert.Equal(2, depo.GetProperty("doluAdet").GetInt32());
        Assert.Equal(2, depo.GetProperty("bosAdet").GetInt32());

        var arac = lokasyonlar.Single(s =>
            s.GetProperty("lokasyonTuru").GetString() == "Arac");
        Assert.Equal(fikstur.AracId.ToString(), arac.GetProperty("aracId").GetString());
        Assert.Equal(1, arac.GetProperty("doluAdet").GetInt32());
        Assert.Equal(0, arac.GetProperty("bosAdet").GetInt32());

        var musteri = lokasyonlar.Single(s =>
            s.GetProperty("musteriId").GetString() == fikstur.MusteriId.ToString());
        Assert.Equal(2, musteri.GetProperty("doluAdet").GetInt32());
        Assert.Equal(1, musteri.GetProperty("bosAdet").GetInt32());

        // Bakiyesiz lokasyon da left-join ile gorunur: musteri2'nin
        // lokasyonu hic hareket gormedi — tupTuruId null, 0/0.
        var bos = lokasyonlar.Single(s =>
            s.GetProperty("musteriId").GetString() == fikstur.Musteri2Id.ToString());
        Assert.Equal(JsonValueKind.Null, bos.GetProperty("tupTuruId").ValueKind);
        Assert.Equal(0, bos.GetProperty("doluAdet").GetInt32());
        Assert.Equal(0, bos.GetProperty("bosAdet").GetInt32());

        // Emanet: Aktif kayit x musteri-lokasyon bakiyesi (2 dolu + 1
        // bos = 3 adet); depozito toplami birim x adet (250 x 3).
        // Kapali emanet rapora girmez; musteri2'nin Aktif emaneti
        // bakiyesiz lokasyonla adet=0/toplam=0 satiri uretir.
        var emanetler = govde.GetProperty("emanetler").EnumerateArray().ToList();
        Assert.Equal(2, emanetler.Count);
        var emanet = emanetler.Single(e =>
            e.GetProperty("musteriId").GetString() == fikstur.MusteriId.ToString());
        Assert.Equal(fikstur.TupTuruId.ToString(), emanet.GetProperty("tupTuruId").GetString());
        Assert.Equal(3, emanet.GetProperty("emanetAdet").GetInt32());
        ParaKontrol(emanet.GetProperty("depozitoBirimTutari"), 250m);
        ParaKontrol(emanet.GetProperty("depozitoToplam"), 750m);

        var sifirEmanet = emanetler.Single(e =>
            e.GetProperty("musteriId").GetString() == fikstur.Musteri2Id.ToString());
        Assert.Equal(0, sifirEmanet.GetProperty("emanetAdet").GetInt32());
        ParaKontrol(sifirEmanet.GetProperty("depozitoBirimTutari"), 300m);
        ParaKontrol(sifirEmanet.GetProperty("depozitoToplam"), 0m);
    }

    [Fact]
    public async Task TupArac_KaynakYok_RaporKaynakYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("env.rapor.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, RaporYolu, belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal("RAPOR_KAYNAK_YOK", govde.GetProperty("code").GetString());
    }

    [Fact]
    public async Task TupArac_YetkisizVeOperator_KararliRet()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.IsletmeKurAsync();

        using var kimsesiz = await ortam.IstekAsync(HttpMethod.Get, RaporYolu);
        Assert.Equal(HttpStatusCode.Unauthorized, kimsesiz.StatusCode);

        await ortam.OperatorEkleAsync("op.env.rapor");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("op.env.rapor");
        using var operatorYanit = await ortam.IstekAsync(HttpMethod.Get, RaporYolu, operatorBelirtec);
        Assert.Equal(HttpStatusCode.Forbidden, operatorYanit.StatusCode);
    }

    [Fact]
    public async Task TupArac_CaprazTenant_SizintiYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("env.rapor.t1");
        await ortam.EnvanterFiksturuKurAsync();

        var (ikinciTenantId, _, _) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("env.rapor.t2", ikinciTenantId);

        // Ikinci tenant'in stok izi yok — kaynak bulunamaz, birinci
        // tenant'in satirlari sizmaz.
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, RaporYolu, ikinciBelirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("RAPOR_KAYNAK_YOK", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    private sealed record Fikstur(
        Guid IsletmeId,
        Guid MusteriId,
        Guid Musteri2Id,
        Guid TupTuruId,
        Guid DepoId,
        Guid AracId,
        Guid DepoLokasyonId,
        Guid AracLokasyonId,
        Guid MusteriLokasyonId);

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

        // Envanter fiksturu: isletme + depo + musteri + tup turu +
        // depo/arac/musteri lokasyonlari + Aktif ve Kapali emanet.
        // Bakiye izleri gercek hareket defteri kayitlariyla uretilir
        // (stok_bakiye dogrudan yazima kapali): TedariktenDoluKabul 5
        // dolu depoya, DepodanAraca 3, AractanMusteriyeTeslim 2,
        // SayimFarkDuzeltme ile depoya 2 bos + musteriye 1 bos (son
        // hareket Simdi'de — kaynakVersiyon bu damga olur).
        public async Task<Fikstur> EnvanterFiksturuKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var dize = hazirlik.TenantDize;
            var tenantBaglami = hazirlik.TenantBaglami;

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
            var musteri = Musteri.Olustur(
                isletme.Id, MusteriTuru.Ticari, "Rapor Musterisi", null, null, Simdi);
            var musteri2 = Musteri.Olustur(
                isletme.Id, MusteriTuru.Bireysel, "Bakiyesiz Musteri", null, null, Simdi);
            var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
            var aracId = Guid.CreateVersion7();

            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                ops.Isletmeler.Add(isletme);
                ops.Depolar.Add(depo);
                await ops.SaveChangesAsync();
            }

            await using (var customers = new CustomersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                customers.Musteriler.AddRange(musteri, musteri2);
                await customers.SaveChangesAsync();
            }

            await using (var cylinders = new CylindersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                cylinders.TupTurleri.Add(tupTuru);
                await cylinders.SaveChangesAsync();

                var aktif = MusteriTupEmaneti.Olustur(
                    isletme.Id, musteri.Id, tupTuru.Id, 250m, Simdi);
                var kapali = MusteriTupEmaneti.Olustur(
                    isletme.Id, musteri.Id, tupTuru.Id, 100m, Once);
                kapali.Kapat(Once.AddHours(1));
                // musteri2: Aktif emanet var ama lokasyonunda hic
                // bakiye yok — adet=0/toplam=0 kenar satiri.
                var bakiyesizEmanet = MusteriTupEmaneti.Olustur(
                    isletme.Id, musteri2.Id, tupTuru.Id, 300m, Simdi);
                cylinders.MusteriTupEmanetleri.AddRange(aktif, kapali, bakiyesizEmanet);
                await cylinders.SaveChangesAsync();
            }

            var depoLok = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Once);
            var aracLok = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Once);
            var musteriLok = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Once);
            var musteri2Lok = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri2.Id, Once);

            await using (var envanter = new InventoryTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                envanter.StokLokasyonlar.AddRange(depoLok, aracLok, musteriLok, musteri2Lok);
                await envanter.SaveChangesAsync();

                // Hareketler siraya bagli (kaynak bakiyesi onceki
                // hareketten dogar); batch siralamasi garanti
                // olmadigindan tek tek yazilir.
                var hareketler = new[]
                {
                    StokHareket.Olustur(
                        isletme.Id, tupTuru.Id, HareketTuru.TedariktenDoluKabul.ToString(),
                        null, null, depoLok.Id, StokDurumu.Dolu, 5,
                        "tedarik-001", null, Once),
                    StokHareket.Olustur(
                        isletme.Id, tupTuru.Id, HareketTuru.DepodanAraca.ToString(),
                        depoLok.Id, StokDurumu.Dolu, aracLok.Id, StokDurumu.Dolu, 3,
                        "yukle-001", null, Once),
                    StokHareket.Olustur(
                        isletme.Id, tupTuru.Id, HareketTuru.AractanMusteriyeTeslim.ToString(),
                        aracLok.Id, StokDurumu.Dolu, musteriLok.Id, StokDurumu.Dolu, 2,
                        "teslim-001", null, Once),
                    StokHareket.Olustur(
                        isletme.Id, tupTuru.Id, HareketTuru.SayimFarkDuzeltme.ToString(),
                        null, null, depoLok.Id, StokDurumu.Bos, 2,
                        "sayim-depo-001", null, Once),
                    StokHareket.Olustur(
                        isletme.Id, tupTuru.Id, HareketTuru.SayimFarkDuzeltme.ToString(),
                        null, null, musteriLok.Id, StokDurumu.Bos, 1,
                        "sayim-mus-001", null, Simdi),
                };
                foreach (var hareket in hareketler)
                {
                    envanter.StokHareketler.Add(hareket);
                    await envanter.SaveChangesAsync();
                }
            }

            return new Fikstur(
                isletme.Id, musteri.Id, musteri2.Id, tupTuru.Id, depo.Id, aracId,
                depoLok.Id, aracLok.Id, musteriLok.Id);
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
