using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-270 / SOT-OPS-004 + SOT-PRI-001: urun katalogu ve guncel liste fiyati
// uclari gercek PostgreSQL uzerinde uctan uca dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class UrunKatalogApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string UrunlerYolu = "/api/v1/urunler";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
    ];

    // AC-3: alanlar, ad sirasi, guncel fiyat ve fiyatsiz urun; pasif urun yok.
    [Fact]
    public async Task Urunler_AktifKatalog_AlanlarVeGuncelFiyatla()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenant = await ortam.TenantKurAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("katalog.liste", tenant);
        var tupTuruId = Guid.CreateVersion7();
        var tup = await Ortam.UrunEkleAsync(
            tenant, "Ev Tupu", UrunTuru.Tup,
            new UrunKatalogBilgisi(UrunBirimi.Adet, "8690000000012", "12 KG", "ev-tupu", tupTuruId));
        var komur = await Ortam.UrunEkleAsync(
            tenant, "Komur", UrunTuru.Diger, new UrunKatalogBilgisi(UrunBirimi.Kilogram));
        await Ortam.UrunEkleAsync(tenant, "Eski Urun", UrunTuru.Diger, pasif: true);
        await Ortam.FiyatEkleAsync(tenant, tup, 900m, Simdi.AddDays(-2));
        await Ortam.FiyatEkleAsync(tenant, tup, 940m, Simdi.AddDays(-1));

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, UrunlerYolu, belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(2, govde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        var urunler = govde.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(["Ev Tupu", "Komur"], urunler.Select(u => u.GetProperty("ad").GetString()));

        var ilk = urunler[0];
        Assert.Equal(tup, ilk.GetProperty("urunId").GetGuid());
        Assert.Equal("TUP", ilk.GetProperty("turu").GetString());
        Assert.Equal("ADET", ilk.GetProperty("birim").GetString());
        Assert.Equal("8690000000012", ilk.GetProperty("barkod").GetString());
        Assert.Equal("12 KG", ilk.GetProperty("ozellik").GetString());
        Assert.Equal("ev-tupu", ilk.GetProperty("gorselAnahtari").GetString());
        Assert.Equal(tupTuruId, ilk.GetProperty("tupTuruId").GetGuid());
        Assert.Equal("940.00", ilk.GetProperty("birimFiyat").GetProperty("tutar").GetString());
        Assert.Equal("TRY", ilk.GetProperty("birimFiyat").GetProperty("paraBirimi").GetString());

        var ikinci = urunler[1];
        Assert.Equal(komur, ikinci.GetProperty("urunId").GetGuid());
        Assert.Equal("DIGER", ikinci.GetProperty("turu").GetString());
        Assert.Equal("KILOGRAM", ikinci.GetProperty("birim").GetString());
        foreach (var alan in new[] { "barkod", "ozellik", "gorselAnahtari", "tupTuruId", "birimFiyat" })
        {
            Assert.Equal(JsonValueKind.Null, ikinci.GetProperty(alan).ValueKind);
        }
    }

    [Theory]
    [InlineData("soba", "Soba|Soba Borusu")]
    [InlineData("  BORU ", "Soba Borusu")]
    [InlineData("pıknık", "Piknik Tupu")]
    [InlineData("PİKNİK", "Piknik Tupu")]
    [InlineData("şofben", "ŞOFBEN")]
    [InlineData("8690000000029", "Piknik Tupu")]
    [InlineData("869000000002", "")]
    [InlineData("%", "")]
    [InlineData("_", "")]
    [InlineData("\\", "")]
    public async Task Urunler_Arama_AdParcasiVeyaTamBarkod(string arama, string beklenen)
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenant = await ortam.TenantKurAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("katalog.arama", tenant);
        await Ortam.UrunEkleAsync(tenant, "Soba", UrunTuru.Diger);
        await Ortam.UrunEkleAsync(tenant, "Soba Borusu", UrunTuru.Diger);
        await Ortam.UrunEkleAsync(tenant, "ŞOFBEN", UrunTuru.Diger);
        await Ortam.UrunEkleAsync(
            tenant, "Piknik Tupu", UrunTuru.Tup, new UrunKatalogBilgisi(UrunBirimi.Adet, "8690000000029"));

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{UrunlerYolu}?arama={Uri.EscapeDataString(arama)}", belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var adlar = (await GovdeAsync(yanit)).GetProperty("data").EnumerateArray()
            .Select(u => u.GetProperty("ad").GetString()).ToList();
        Assert.Equal(beklenen.Split('|', StringSplitOptions.RemoveEmptyEntries), adlar);
    }

    [Fact]
    public async Task Urunler_Sayfalama_ToplamVeIkinciSayfa()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenant = await ortam.TenantKurAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("katalog.sayfa", tenant);
        foreach (var ad in new[] { "A", "B", "C" })
        {
            await Ortam.UrunEkleAsync(tenant, ad, UrunTuru.Diger);
        }

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{UrunlerYolu}?page=2&pageSize=2", belirtec);

        var govde = await GovdeAsync(yanit);
        Assert.Equal("C", Assert.Single(govde.GetProperty("data").EnumerateArray()).GetProperty("ad").GetString());
        Assert.Equal(3, govde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        Assert.Equal(2, govde.GetProperty("pagination").GetProperty("totalPages").GetInt32());
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=101")]
    [InlineData("page=2147483647&pageSize=100")]
    [InlineData("page=42949674&pageSize=100")]
    [InlineData("arama=%20")]
    [InlineData("arama=%00")]
    public async Task Urunler_GecersizParametre_400(string sorgu)
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenant = await ortam.TenantKurAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("katalog.gecersiz", tenant);

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, $"{UrunlerYolu}?{sorgu}", belirtec);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
        Assert.Equal("VALIDATION_FAILED", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    // AC-4
    [Fact]
    public async Task GuncelFiyat_EnYeniKayitVeKararliRetler()
    {
        await using var ortam = await OrtamOlusturAsync();
        var tenant = await ortam.TenantKurAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("katalog.fiyat", tenant);
        var fiyatli = await Ortam.UrunEkleAsync(tenant, "Soba", UrunTuru.Diger);
        var fiyatsiz = await Ortam.UrunEkleAsync(tenant, "Boru", UrunTuru.Diger);
        var pasif = await Ortam.UrunEkleAsync(tenant, "Eski", UrunTuru.Diger, pasif: true);
        await Ortam.FiyatEkleAsync(tenant, fiyatli, 3450m, Simdi.AddDays(-1));
        await Ortam.FiyatEkleAsync(tenant, fiyatli, 3000m, Simdi.AddDays(-3));
        await Ortam.FiyatEkleAsync(tenant, pasif, 10m, Simdi);

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, FiyatYolu(fiyatli), belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(fiyatli, govde.GetProperty("urunId").GetGuid());
        Assert.Equal("3450.00", govde.GetProperty("birimFiyat").GetProperty("tutar").GetString());

        await RetKontrolAsync(ortam, FiyatYolu(fiyatsiz), belirtec, "FIYAT_YOK");
        await RetKontrolAsync(ortam, FiyatYolu(pasif), belirtec, "NOT_FOUND");
        await RetKontrolAsync(ortam, FiyatYolu(Guid.CreateVersion7()), belirtec, "NOT_FOUND");
    }

    // AC-5 / INV-TEN: kimlik siniri ve tenant izolasyonu.
    [Fact]
    public async Task Uclar_OturumsuzOperatorVeBaskaTenant_ErisimVermez()
    {
        await using var ortam = await OrtamOlusturAsync();
        var sahip = await ortam.TenantKurAsync();
        var baska = await ortam.TenantKurAsync();
        var urun = await Ortam.UrunEkleAsync(sahip, "Soba", UrunTuru.Diger);
        await Ortam.FiyatEkleAsync(sahip, urun, 3450m, Simdi);
        await ortam.OperatorEkleAsync("op.katalog");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("op.katalog");
        var baskaBelirtec = await ortam.KullaniciOturumuAcAsync("katalog.baska", baska);

        foreach (var yol in new[] { UrunlerYolu, FiyatYolu(urun) })
        {
            using var oturumsuz = await ortam.IstekAsync(HttpMethod.Get, yol);
            Assert.Equal(HttpStatusCode.Unauthorized, oturumsuz.StatusCode);
            using var operatorYanit = await ortam.IstekAsync(HttpMethod.Get, yol, operatorBelirtec);
            Assert.Equal(HttpStatusCode.Forbidden, operatorYanit.StatusCode);
        }

        using var liste = await ortam.IstekAsync(HttpMethod.Get, UrunlerYolu, baskaBelirtec);
        Assert.Equal(HttpStatusCode.OK, liste.StatusCode);
        Assert.Empty((await GovdeAsync(liste)).GetProperty("data").EnumerateArray());
        await RetKontrolAsync(ortam, FiyatYolu(urun), baskaBelirtec, "NOT_FOUND");
    }

    private static string FiyatYolu(Guid urunId) => $"{UrunlerYolu}/{urunId}/guncel-fiyat";

    private static async Task RetKontrolAsync(Ortam ortam, string yol, string belirtec, string kod)
    {
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal(kod, (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    private sealed record TenantHazirligi(
        Guid TenantId, Guid IsletmeId, string TenantDize, DogrulanmisTenantBaglami TenantBaglami);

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

    private static async Task<JsonElement> GovdeAsync(HttpResponseMessage yanit) =>
        await yanit.Content.ReadFromJsonAsync<JsonElement>();

    private sealed class Ortam(
        PostgreSqlKonteyneri postgreSql,
        string masterDize,
        TenantApiFabrikasi fabrika,
        HttpClient istemci) : IAsyncDisposable
    {
        public async Task<TenantHazirligi> TenantKurAsync()
        {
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

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var hazirlik = new TenantHazirligi(
                tenant.Id, isletme.Id, tenantDize, SentetikTenantBaglamiCozucu.Coz(tenant));
            await using var ops = OpsBaglami(hazirlik);
            ops.Isletmeler.Add(isletme);
            await ops.SaveChangesAsync();
            return hazirlik;
        }

        public async Task<string> KullaniciOturumuAcAsync(string kullaniciAdi, TenantHazirligi tenant)
        {
            await using var baglam = PostgreSqlKonteyneri.IdentityBaglamiOlustur(masterDize);
            baglam.Add(Kullanici.Olustur(tenant.TenantId, kullaniciAdi, Parola));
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

        public static async Task<Guid> UrunEkleAsync(
            TenantHazirligi tenant, string ad, UrunTuru turu, UrunKatalogBilgisi? bilgi = null, bool pasif = false)
        {
            var urun = Urun.Olustur(tenant.IsletmeId, ad, turu, Simdi);
            if (bilgi is not null)
            {
                urun.KatalogBilgisiYaz(bilgi, Simdi);
            }

            if (pasif)
            {
                urun.Pasiflestir(Simdi);
            }

            await using var ops = OpsBaglami(tenant);
            ops.Urunler.Add(urun);
            await ops.SaveChangesAsync();
            return urun.Id;
        }

        public static async Task FiyatEkleAsync(
            TenantHazirligi tenant, Guid urunId, decimal tutar, DateTimeOffset zaman)
        {
            await using var pricing = new PricingTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<PricingTenantVeritabaniBaglami>()
                    .UseNpgsql(tenant.TenantDize).Options,
                tenant.TenantBaglami);
            pricing.UrunFiyatKayitlari.Add(UrunFiyatKaydi.Olustur(tenant.IsletmeId, urunId, tutar, zaman));
            await pricing.SaveChangesAsync();
        }

        private static TenantOperationsTenantVeritabaniBaglami OpsBaglami(TenantHazirligi tenant) =>
            new(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(tenant.TenantDize).Options,
                tenant.TenantBaglami);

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
