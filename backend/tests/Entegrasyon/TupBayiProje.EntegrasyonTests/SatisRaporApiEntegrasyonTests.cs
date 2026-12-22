using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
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

// TBP-181 / SOT-REP-001 + Rapor-ve-Bildirim sozlesmesi 2-4: gunluk
// satis raporu Sales'in rapor_satis_gun projection'indan beslenir —
// trigger besleme, brut/duzeltme kolon ayrimi, odeme kirilimi, rebuild
// determinizmi, uyum fark kaydi, damgalar ve RAPOR_KAYNAK_YOK
// uctan uca dogrulanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class SatisRaporApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string RaporYolu = "/api/v1/satis-raporlari/gunluk";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Gun = DateOnly.FromDateTime(Simdi.UtcDateTime);
    private static readonly DateTimeOffset Dun = Simdi.AddDays(-1);
    private static readonly DateOnly DunGunu = DateOnly.FromDateTime(Dun.UtcDateTime);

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
    public async Task GunlukListe_DoluVeri_KovalarVeDamgalar()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor");
        await ortam.SatisFiksturuKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={DunGunu:yyyy-MM-dd}&bitis={Gun:yyyy-MM-dd}", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("uretilmeZamani").GetDateTimeOffset().ToString("O"));
        Assert.Equal(DunGunu.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            govde.GetProperty("baslangic").GetString());
        // kaynakVersiyon = en son kaynak gecis zamani (ters Simdi'de).
        Assert.Equal(
            Simdi.ToString("O"),
            govde.GetProperty("kaynakVersiyon").GetDateTimeOffset().ToString("O"));

        var satirlar = govde.GetProperty("satirlar").EnumerateArray().ToList();
        Assert.Equal(2, satirlar.Count);

        // Bugun: 3 brut tamamlanan (120 nakit + 80 parcali + 30
        // sonradan-iptal — brut netlestirilmez); reversal satir
        // 'satis-ters:%' kalibiyla brut disi kalir. 30'luk satis
        // ayrica iptal kolonuna, 60'lik dun tamamlanan satis ters
        // kolonuna bugun duzeltme yazar.
        var bugun = satirlar.Single(s => s.GetProperty("isGunu").GetString()
            == Gun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal(3, bugun.GetProperty("tamamlananAdet").GetInt32());
        ParaKontrol(bugun.GetProperty("tamamlananTutar"), 230m);
        ParaKontrol(bugun.GetProperty("nakitTutar"), 180m);
        ParaKontrol(bugun.GetProperty("kartTutar"), 50m);
        ParaKontrol(bugun.GetProperty("bankaTutar"), 0m);
        ParaKontrol(bugun.GetProperty("cariTutar"), 0m);
        Assert.Equal(1, bugun.GetProperty("iptalAdet").GetInt32());
        ParaKontrol(bugun.GetProperty("iptalTutar"), 30m);
        Assert.Equal(1, bugun.GetProperty("tersAdet").GetInt32());
        ParaKontrol(bugun.GetProperty("tersTutar"), 60m);

        // Dun: orijinal 60'lik satis dun tamamlandi — brut dun kovasinda
        // kalir; ters duzeltmesi bugune yazilir (kolonlar netlestirilmez).
        var dun = satirlar.Single(s => s.GetProperty("isGunu").GetString()
            == DunGunu.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal(1, dun.GetProperty("tamamlananAdet").GetInt32());
        ParaKontrol(dun.GetProperty("tamamlananTutar"), 60m);
        Assert.Equal(0, dun.GetProperty("tersAdet").GetInt32());
    }

    [Fact]
    public async Task GunlukListe_KaynakYok_RaporKaynakYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={Gun:yyyy-MM-dd}&bitis={Gun:yyyy-MM-dd}", belirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal("RAPOR_KAYNAK_YOK", govde.GetProperty("code").GetString());
    }

    [Fact]
    public async Task GunlukListe_AralikDisindaBos_BosListeDamgali()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor.bosaralik");
        await ortam.SatisFiksturuKurAsync();

        var uzak = Gun.AddDays(-40);
        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={uzak:yyyy-MM-dd}&bitis={uzak.AddDays(5):yyyy-MM-dd}",
            belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Empty(govde.GetProperty("satirlar").EnumerateArray());
        Assert.NotEqual(JsonValueKind.Null, govde.GetProperty("kaynakVersiyon").ValueKind);
    }

    [Fact]
    public async Task GunlukListe_GecersizAralik_400()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor.aralik");

        using var ters = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={Gun:yyyy-MM-dd}&bitis={DunGunu:yyyy-MM-dd}", belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, ters.StatusCode);

        using var uzun = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic=2026-01-01&bitis=2026-12-31", belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, uzun.StatusCode);

        using var bozuk = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic=bozuk&bitis={Gun:yyyy-MM-dd}", belirtec);
        Assert.Equal(HttpStatusCode.BadRequest, bozuk.StatusCode);
    }

    [Fact]
    public async Task GunlukListe_YetkisizVeOperator_KararliRet()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.IsletmeKurAsync();

        using var kimsesiz = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={Gun:yyyy-MM-dd}&bitis={Gun:yyyy-MM-dd}");
        Assert.Equal(HttpStatusCode.Unauthorized, kimsesiz.StatusCode);

        await ortam.OperatorEkleAsync("op.rapor");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("op.rapor");
        using var operatorYanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={Gun:yyyy-MM-dd}&bitis={Gun:yyyy-MM-dd}",
            operatorBelirtec);
        Assert.Equal(HttpStatusCode.Forbidden, operatorYanit.StatusCode);
    }

    [Fact]
    public async Task GunlukListe_CaprazTenant_SizintiYok()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor.t1");
        await ortam.SatisFiksturuKurAsync();

        var (ikinciTenantId, _, _) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("satis.rapor.t2", ikinciTenantId);

        // Ikinci tenant'in isletmesi bile yok — rapor kaynak bulamaz.
        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, $"{RaporYolu}?baslangic={Gun:yyyy-MM-dd}&bitis={Gun:yyyy-MM-dd}",
            ikinciBelirtec);
        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("RAPOR_KAYNAK_YOK", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task RebuildVeUyum_DeterministikVeFarkKaydi()
    {
        await using var ortam = await OrtamOlusturAsync();
        await ortam.SatisFiksturuKurAsync();
        var (_, tenantDize, tenantBaglami) = ortam.Hazirlik();

        // Rebuild ayni ledger'dan ayni kovayi uretir: once mevcut
        // satirlari yakala, rebuild calistir, birebir karsilastir.
        List<RaporSatisGun> once;
        await using (var baglam = SatisBaglami(tenantDize, tenantBaglami))
        {
            once = await baglam.RaporSatisGunler.AsNoTracking()
                .OrderBy(rapor => rapor.IsGunu).ToListAsync();
        }

        await using (var baglanti = new NpgsqlConnection(tenantDize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await using var komut = new NpgsqlCommand(
                "SELECT tup.rapor_satis_gun_rebuild($1)", baglanti, islem);
            komut.Parameters.AddWithValue(await IsletmeIdAsync(tenantDize));
            await komut.ExecuteNonQueryAsync();
            await islem.CommitAsync();
        }

        List<RaporSatisGun> sonra;
        await using (var baglam = SatisBaglami(tenantDize, tenantBaglami))
        {
            sonra = await baglam.RaporSatisGunler.AsNoTracking()
                .OrderBy(rapor => rapor.IsGunu).ToListAsync();
        }

        Assert.Equal(once.Count, sonra.Count);
        for (var i = 0; i < once.Count; i++)
        {
            Assert.Equal(once[i].IsGunu, sonra[i].IsGunu);
            Assert.Equal(once[i].TamamlananAdet, sonra[i].TamamlananAdet);
            Assert.Equal(once[i].TamamlananTutar, sonra[i].TamamlananTutar);
            Assert.Equal(once[i].IptalAdet, sonra[i].IptalAdet);
            Assert.Equal(once[i].TersAdet, sonra[i].TersAdet);
            Assert.Equal(once[i].GuncellemeZamani, sonra[i].GuncellemeZamani);
        }

        // Uyum temiz kosuda "drift yok" kaydi; ardindan guard devre
        // disi birakilip drift enjekte edilir — uyum farki gorunur
        // kayitla yazip rebuild ile onarir (sessiz duzeltme yok).
        var isletmeId = await IsletmeIdAsync(tenantDize);
        SatisRaporUyumlastirici.UyumSonucu temiz;
        await using (var baglam = SatisBaglami(tenantDize, tenantBaglami))
        {
            temiz = await new SatisRaporUyumlastirici(baglam)
                .UyumlaAsync(isletmeId, onar: false);
        }
        Assert.False(temiz.DriftVar);
        Assert.False(temiz.Onarildi);

        await using (var baglanti = new NpgsqlConnection(tenantDize))
        {
            await baglanti.OpenAsync();
            foreach (var sql in new[]
            {
                "ALTER TABLE tup.rapor_satis_gun DISABLE TRIGGER trg_rsg_dogrudan",
                null!,
                "ALTER TABLE tup.rapor_satis_gun ENABLE TRIGGER trg_rsg_dogrudan",
            })
            {
                await using var komut = sql is not null
                    ? new NpgsqlCommand(sql, baglanti)
                    : new NpgsqlCommand(
                        "UPDATE tup.rapor_satis_gun SET tamamlanan_adet = tamamlanan_adet + 5 " +
                        "WHERE isletme_id = $1 AND is_gunu = $2", baglanti);
                if (sql is null)
                {
                    komut.Parameters.AddWithValue(isletmeId);
                    komut.Parameters.AddWithValue(Gun.ToDateTime(TimeOnly.MinValue));
                }

                await komut.ExecuteNonQueryAsync();
            }
        }

        SatisRaporUyumlastirici.UyumSonucu driftli;
        await using (var baglam = SatisBaglami(tenantDize, tenantBaglami))
        {
            driftli = await new SatisRaporUyumlastirici(baglam)
                .UyumlaAsync(isletmeId, onar: true);
        }
        Assert.True(driftli.DriftVar);
        Assert.True(driftli.Onarildi);
        Assert.Contains(driftli.Farklar, f => f.Alan == "tamamlanan_adet");

        // rapor_satis_uyum append-only izi: iki calisma kaydi kalici.
        await using (var baglam = SatisBaglami(tenantDize, tenantBaglami))
        {
            var kayitlar = await baglam.RaporUyumlar.AsNoTracking()
                .Where(kayit => kayit.IsletmeId == isletmeId)
                .ToListAsync();
            Assert.Equal(2, kayitlar.Count);
            Assert.Contains(kayitlar, k => !k.DriftVar);
            Assert.Contains(kayitlar, k => k.DriftVar && k.Onarildi);
        }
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

    private static SalesTenantVeritabaniBaglami SatisBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami);

    private static async Task<Guid> IsletmeIdAsync(string tenantDize)
    {
        await using var baglanti = new NpgsqlConnection(tenantDize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT id FROM tup.isletme LIMIT 1", baglanti);
        return (Guid)(await komut.ExecuteScalarAsync())!;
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

        public (Guid TenantId, string TenantDize, DogrulanmisTenantBaglami Baglam) Hazirlik()
        {
            var hazirlik = _hazirlik ?? throw new InvalidOperationException("Tenant hazirlanmadi.");
            return (hazirlik.TenantId, hazirlik.TenantDize, hazirlik.TenantBaglami);
        }

        private TenantHazirligi HazirlikKaydi() =>
            _hazirlik ?? throw new InvalidOperationException("Tenant hazirlanmadi.");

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

        // Satis fiksturu: isletme + ayarlar + musteri + tup turu.
        // Bugun: 120'lik nakit ve 80'lik parcali (50 kart + 30 nakit)
        // tamamlanan, 30'luk tamamlanip iptal olan satis; dun
        // tamamlanan 60'lik satis bugun Ters'e gider (reversal satiri
        // 'satis-ters:' anahtariyla brut disi). Ayrica taslak silme
        // (Taslak->Iptal) kova uretmez.
        public async Task SatisFiksturuKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var dize = hazirlik.TenantDize;
            var tenantBaglami = hazirlik.TenantBaglami;

            var isletme = Isletme.Olustur("Bayii", Simdi);
            var musteri = Musteri.Olustur(
                isletme.Id, MusteriTuru.Ticari, "Rapor Musterisi", null, null, Simdi);
            var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);

            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                ops.Isletmeler.Add(isletme);
                ops.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
                await ops.SaveChangesAsync();
            }

            await using (var customers = new CustomersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                customers.Musteriler.Add(musteri);
                await customers.SaveChangesAsync();
            }

            await using (var cylinders = new CylindersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                    .UseNpgsql(dize).Options,
                tenantBaglami))
            {
                cylinders.TupTurleri.Add(tupTuru);
                await cylinders.SaveChangesAsync();
            }

            await using (var sales = SatisBaglami(dize, tenantBaglami))
            {
                var bugunNakit = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"rapor-nakit-{Guid.NewGuid():N}", "ozet", Simdi);
                bugunNakit.KalemEkle(tupTuru.Id, 1, 0, 120m, 0m);
                bugunNakit.OdemeEkle(OdemeTuru.Nakit, 120m);

                var bugunParcali = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"rapor-parcali-{Guid.NewGuid():N}", "ozet", Simdi);
                bugunParcali.KalemEkle(tupTuru.Id, 1, 0, 80m, 0m);
                bugunParcali.OdemeEkle(OdemeTuru.Kart, 50m);
                bugunParcali.OdemeEkle(OdemeTuru.Nakit, 30m);

                var iptal = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"rapor-iptal-{Guid.NewGuid():N}", "ozet", Simdi);
                iptal.KalemEkle(tupTuru.Id, 1, 0, 30m, 0m);
                iptal.OdemeEkle(OdemeTuru.Nakit, 30m);

                var dunlu = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"rapor-dun-{Guid.NewGuid():N}", "ozet", Dun.AddHours(-1));
                dunlu.KalemEkle(tupTuru.Id, 1, 0, 60m, 0m);
                dunlu.OdemeEkle(OdemeTuru.Nakit, 60m);

                // Taslak silme — iptal_zamani gune kova uretmez.
                var taslakSilme = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"rapor-tsl-{Guid.NewGuid():N}", "ozet", Simdi);

                // Reversal satiri: idempotency 'satis-ters:{orijinal}'
                // kalibi — Tamamla'da tersSatisId orijinali isaretler.
                var tersSatis = Satis.TaslakOlustur(
                    isletme.Id, musteri.Id, $"satis-ters:{Guid.NewGuid():N}", "ozet", Simdi);
                tersSatis.KalemEkle(tupTuru.Id, 1, 0, 60m, 0m);
                tersSatis.OdemeEkle(OdemeTuru.Nakit, 60m);

                sales.Satislar.AddRange(
                    bugunNakit, bugunParcali, iptal, dunlu, taslakSilme, tersSatis);
                await sales.SaveChangesAsync();

                bugunNakit.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                bugunParcali.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                iptal.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi);
                dunlu.Tamamla($"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Dun);
                tersSatis.Tamamla(
                    $"SAT-{Guid.NewGuid():N}"[..10].ToUpperInvariant(), Simdi, dunlu.Id);
                taslakSilme.IptalEt(Simdi);
                await sales.SaveChangesAsync();

                iptal.IptalEt(Simdi);
                dunlu.TersBagla(tersSatis.Id, Simdi);
                await sales.SaveChangesAsync();
            }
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
