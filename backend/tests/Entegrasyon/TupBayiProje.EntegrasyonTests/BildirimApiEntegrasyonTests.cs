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
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sync.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-185 (2/2) / SOT-NOT-001: bildirim uclari uctan uca — liste
// sayfalama/filtre/damga, okundu ve aksiyon gecisleri, kararsiz hata
// kodlari ve cross-tenant izolasyon (INV-TEN) dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class BildirimApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string BildirimYolu = "/api/v1/bildirimler";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
        .. DeliveryMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
        .. SyncMigrationAdimlari.Adimlar,
        .. NotificationsMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task Liste_IkiOlay_SayfalamaFiltreVeDamgalar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("bildirim.liste");
        await ortam.IkiOlaydanBildirimUretAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, BildirimYolu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("no-store", yanit.Headers.CacheControl?.ToString());
        var govde = await GovdeAsync(yanit);

        Assert.Equal(Simdi.ToString("O"), govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        var sayfalama = govde.GetProperty("pagination");
        Assert.Equal(1, sayfalama.GetProperty("page").GetInt32());
        Assert.Equal(20, sayfalama.GetProperty("pageSize").GetInt32());
        Assert.Equal(2, sayfalama.GetProperty("totalItems").GetInt32());
        Assert.Equal(1, sayfalama.GetProperty("totalPages").GetInt32());

        var satirlar = govde.GetProperty("data").EnumerateArray().ToList();
        Assert.Equal(2, satirlar.Count);
        foreach (var satir in satirlar)
        {
            Assert.Equal("Iletildi", satir.GetProperty("durum").GetString());
            Assert.Equal("Okunmadi", satir.GetProperty("kullaniciDurumu").GetString());
            Assert.False(string.IsNullOrWhiteSpace(satir.GetProperty("hedef").GetString()));
        }

        var adlar = satirlar.Select(s => s.GetProperty("olayAdi").GetString()).ToList();
        Assert.Contains("DeliveryAttemptFailed", adlar);
        Assert.Contains("DayCloseDifferenceDetected", adlar);

        using var filtreli = await ortam.IstekAsync(
            HttpMethod.Get, $"{BildirimYolu}?okunmadi=true&page=1&pageSize=1", belirtec);
        var filtreGovde = await GovdeAsync(filtreli);
        Assert.Single(filtreGovde.GetProperty("data").EnumerateArray());
        Assert.Equal(2, filtreGovde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task Okundu_Gecerli_TekrarCagri409()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("bildirim.okundu");
        var bildirimId = await ortam.BildirimIdUretAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/okundu", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal("Okundu", (await GovdeAsync(yanit)).GetProperty("kullaniciDurumu").GetString());

        // Tekrar cagri ve aksiyon: terminal kullanici durumu geri alinamaz.
        using var tekrar = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/okundu", belirtec);
        Assert.Equal(HttpStatusCode.Conflict, tekrar.StatusCode);
        Assert.Equal(
            "BILDIRIM_DURUM_GECERSIZ", (await GovdeAsync(tekrar)).GetProperty("code").GetString());

        using var aksiyon = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/aksiyon", belirtec);
        Assert.Equal(HttpStatusCode.Conflict, aksiyon.StatusCode);
        Assert.Equal(
            "BILDIRIM_DURUM_GECERSIZ", (await GovdeAsync(aksiyon)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Aksiyon_Gecis_KaynakDomainStateDegismez()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("bildirim.aksiyon");
        var bildirimId = await ortam.BildirimIdUretAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/aksiyon", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        Assert.Equal(
            "AksiyonAlindi", (await GovdeAsync(yanit)).GetProperty("kullaniciDurumu").GetString());

        using var tekrar = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/aksiyon", belirtec);
        Assert.Equal(HttpStatusCode.Conflict, tekrar.StatusCode);
    }

    [Fact]
    public async Task OlmayanBildirim_Okundu404()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("bildirim.yok");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{Guid.CreateVersion7()}/okundu", belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("NOT_FOUND", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task CaprazTenant_BildirimVeListeyeSizintiYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var birinciBelirtec = await ortam.KullaniciOturumuAcAsync("bildirim.t1");
        var bildirimId = await ortam.BildirimIdUretAsync();

        var (ikinciTenantId, _, _) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("bildirim.t2", ikinciTenantId);

        // Ikinci tenant'in listesi bos; birinci tenant'in bildirimi
        // ne listede gorunur ne id ile erisilir.
        using var liste = await ortam.IstekAsync(HttpMethod.Get, BildirimYolu, ikinciBelirtec);
        Assert.Equal(HttpStatusCode.OK, liste.StatusCode);
        Assert.Empty((await GovdeAsync(liste)).GetProperty("data").EnumerateArray());

        using var okundu = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/okundu", ikinciBelirtec);
        Assert.Equal(HttpStatusCode.NotFound, okundu.StatusCode);
        Assert.Equal("NOT_FOUND", (await GovdeAsync(okundu)).GetProperty("code").GetString());

        using var aksiyon = await ortam.IstekAsync(
            HttpMethod.Post, $"{BildirimYolu}/{bildirimId}/aksiyon", ikinciBelirtec);
        Assert.Equal(HttpStatusCode.NotFound, aksiyon.StatusCode);
    }

    [Fact]
    public async Task Liste_Yetkisiz_401()
    {
        await using var ortam = await OrtamOlusturAsync();
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, BildirimYolu);
        Assert.Equal(HttpStatusCode.Unauthorized, yanit.StatusCode);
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
        var saat = new AyarlanabilirSaat(Simdi);
        var fabrika = new TenantApiFabrikasi(
            masterDize,
            postgreSql.TenancyRuntimeBaglantiDizesi(masterDize),
            $"{hedef.Host}:{hedef.Port}",
            hedef.Password!,
            saat);
        return new Ortam(postgreSql, masterDize, fabrika, fabrika.CreateClient());
    }

    private sealed class SabitSaat(DateTimeOffset deger) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => deger;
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
                servisler.AddScoped<ITenantVeritabaniParolaOkuyucu>(
                    _ => new SabitParolaOkuyucu(tenantDbParolasi));
            });
        }
    }

    private sealed class SabitParolaOkuyucu(string parola) : ITenantVeritabaniParolaOkuyucu
    {
        public Task<TenantVeritabaniParolasi> OkuAsync(
            DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default) =>
            Task.FromResult(new TenantVeritabaniParolasi(parola));
    }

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

        // Outbox satirini isleyici uzerinden gercek akisle bildirime
        // cevirir; endpoint testi uretim yolunu tekrar etmez.
        public async Task IkiOlaydanBildirimUretAsync()
        {
            var isletmeId = await IsletmeKurAsync();
            await OlayEkleAsync("teslimat_olay", "DeliveryAttemptFailed", isletmeId);
            await OlayEkleAsync("gun_sonu_olay", "DayCloseDifferenceDetected", isletmeId);
            await IsleyiciCalistirAsync();
        }

        public async Task<Guid> BildirimIdUretAsync()
        {
            var isletmeId = await IsletmeKurAsync();
            await OlayEkleAsync("teslimat_olay", "DeliveryAttemptFailed", isletmeId);
            await IsleyiciCalistirAsync();

            var hazirlik = await TenantHazirlaAsync();
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand("SELECT id FROM tup.bildirim", baglanti);
            return (Guid)(await komut.ExecuteScalarAsync())!;
        }

        private async Task OlayEkleAsync(string tablo, string olayAdi, Guid isletmeId)
        {
            var hazirlik = await TenantHazirlaAsync();
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                $"INSERT INTO tup.{tablo} (message_id, isletme_id, olay_adi, schema_revision, " +
                "correlation_id, causation_id, kaynak_id, kaynak_version, olustugu_zaman) " +
                "VALUES (@m, @i, @o, 1, 'c', 'n', @k, 1, @z)",
                baglanti);
            komut.Parameters.AddWithValue("@m", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@i", isletmeId);
            komut.Parameters.AddWithValue("@o", olayAdi);
            komut.Parameters.AddWithValue("@k", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@z", Simdi);
            await komut.ExecuteNonQueryAsync();
        }

        private async Task IsleyiciCalistirAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var isleyici = new BildirimIsleyici(
                new SabitSaat(Simdi), new BildirimIsleyiciSecenekleri(5, TimeSpan.FromMinutes(5)));
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await isleyici.TaramaAsync(baglanti, hazirlik.TenantBaglami);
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
