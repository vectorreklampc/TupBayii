using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-183 / SOT-ACC-001/002 + Rapor-ve-Bildirim sozlesmesi 2-4:
// FinansRaporUclari gercek tenant DB'ye karsi uctan uca dogrulanir.
// Beklenen tutarlar senaryodan elle hesaplanir; projection'dan okunmaz.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class FinansRaporApiEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Parola = "Guclu-Parola-42!";
    private const string KasaYolu = "/api/v1/finans-raporlari/kasa-gunluk";
    private const string KasaAralik = KasaYolu + "?baslangic=2026-12-28&bitis=2026-12-29";
    private const string CariYolu = "/api/v1/finans-raporlari/cari-bakiye";
    private const string OperatorOturumYolu = "/api/v1/operator-oturumlar";

    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Dun = Simdi.AddDays(-1);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task KasaGunluk_KapaliVeAcikGun_TutarlarGunSonuVeDamgalar()
    {
        // Dun: 100 acilis + 30 nakit + 70 kart - 20 gider; sayim 108 →
        // beklenen 110, fark -2, onay bekler. Bugun: dunku kartin
        // duzeltmesi → kart neti -70, gun sonu yok.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.kasa");
        var kasaId = await ortam.IkiGunlukKasaKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasaAralik, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);

        Assert.Equal(Simdi, govde.GetProperty("uretilmeZamani").GetDateTimeOffset());
        Assert.Equal(Simdi, govde.GetProperty("kaynakVersiyon").GetDateTimeOffset());
        Assert.Equal("2026-12-28", govde.GetProperty("baslangic").GetString());
        Assert.Equal("2026-12-29", govde.GetProperty("bitis").GetString());
        var satirlar = govde.GetProperty("satirlar").EnumerateArray().ToArray();
        Assert.Equal(2, satirlar.Length);

        var dun = satirlar[0];
        Assert.Equal("2026-12-28", dun.GetProperty("isGunu").GetString());
        Assert.Equal(kasaId, dun.GetProperty("kasaId").GetGuid());
        Assert.Equal("Ana Kasa", dun.GetProperty("kasaAdi").GetString());
        ParaKontrol(dun.GetProperty("nakitGiris"), 130m);
        ParaKontrol(dun.GetProperty("nakitCikis"), 20m);
        ParaKontrol(dun.GetProperty("kartNet"), 70m);
        ParaKontrol(dun.GetProperty("bankaNet"), 0m);
        Assert.Equal("FARK_ONAYI_BEKLIYOR", dun.GetProperty("gunSonuDurumu").GetString());
        ParaKontrol(dun.GetProperty("sayilanTutar"), 108m);
        ParaKontrol(dun.GetProperty("beklenenTutar"), 110m);
        ParaKontrol(dun.GetProperty("fark"), -2m);

        var bugun = satirlar[1];
        Assert.Equal("2026-12-29", bugun.GetProperty("isGunu").GetString());
        ParaKontrol(bugun.GetProperty("nakitGiris"), 0m);
        ParaKontrol(bugun.GetProperty("kartNet"), -70m);
        Assert.Equal(1, bugun.GetProperty("hareketSayisi").GetInt32());
        foreach (var alan in new[] { "gunSonuDurumu", "sayilanTutar", "beklenenTutar", "fark" })
        {
            Assert.Equal(JsonValueKind.Null, bugun.GetProperty(alan).ValueKind);
        }
    }

    [Fact]
    public async Task KasaGunluk_AralikDisi_BosListeAmaKaynakVar()
    {
        // Aralik tam 92 gundur — izin verilen en genis istek.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.aralik");
        await ortam.IkiGunlukKasaKurAsync();

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, KasaYolu + "?baslangic=2026-01-01&bitis=2026-04-02", belirtec);

        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Empty(govde.GetProperty("satirlar").EnumerateArray());
        Assert.Equal(Simdi, govde.GetProperty("kaynakVersiyon").GetDateTimeOffset());
    }

    [Fact]
    public async Task KasaGunluk_KapaliVeSayilmisGun_DurumBankaVeSayimFarki()
    {
        // Dun: 100 acilis + 50 banka, sayim 98 → -2 fark onaylanip
        // kapandi. Bugun: 40 acilis, sayim 40 → acik kayit.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.kapali");
        await ortam.KapaliVeSayilmisGunKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasaAralik, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var satirlar = (await GovdeAsync(yanit)).GetProperty("satirlar").EnumerateArray().ToArray();
        Assert.Equal(2, satirlar.Length);

        var dun = satirlar[0];
        Assert.Equal("KAPALI", dun.GetProperty("gunSonuDurumu").GetString());
        ParaKontrol(dun.GetProperty("nakitGiris"), 100m);
        ParaKontrol(dun.GetProperty("nakitCikis"), 0m);
        ParaKontrol(dun.GetProperty("bankaNet"), 50m);
        ParaKontrol(dun.GetProperty("sayimFarki"), -2m);
        ParaKontrol(dun.GetProperty("fark"), -2m);

        var bugun = satirlar[1];
        Assert.Equal("ACIK", bugun.GetProperty("gunSonuDurumu").GetString());
        ParaKontrol(bugun.GetProperty("sayilanTutar"), 40m);
        ParaKontrol(bugun.GetProperty("fark"), 0m);
    }

    [Theory]
    [InlineData(KasaAralik)]
    [InlineData(CariYolu)]
    public async Task Rapor_KaynakYok_RaporKaynakYok(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.bos");
        await ortam.IsletmeKurAsync();

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, belirtec);

        Assert.Equal(HttpStatusCode.NotFound, yanit.StatusCode);
        Assert.Equal("RAPOR_KAYNAK_YOK", (await GovdeAsync(yanit)).GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("")]
    [InlineData("?baslangic=2026-12-29&bitis=2026-12-28")]
    [InlineData("?baslangic=29.12.2026&bitis=30.12.2026")]
    [InlineData("?baslangic=2026-09-28&bitis=2026-12-29")]
    public async Task KasaGunluk_GecersizAralik_DogrulamaHatasi(string sorgu)
    {
        // Son satir 93 gun — sinir 92.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.gecersiz");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, KasaYolu + sorgu, belirtec);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
    }

    [Fact]
    public async Task CariBakiye_KarmaDefter_OnceKendiSatisiSonraEnEskiBorcKapanir()
    {
        // Vade 30 gun, hesap gunu 2026-12-29. Satislar:
        //   01.08 100 (vade 31.08) · 20.10 200 (vade 19.11, 40 gun)
        //   20.12 50 pesin 50     · 20.12 80 pesin 30 (vade 19.01)
        //   01.11 40 iptal.
        // 28.12 tahsilat 120 → 100'u kapatir, 200'den 20 duser.
        // 28.12 tahsilat 25 terslendi → etkisiz.
        // Acik: 31-60 gun 180 + vadesi gelmemis 50 = net 230.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.cari");
        var musteriId = await ortam.MusteriKurAsync("Vadeli Market", vadeGunu: 30);
        await ortam.SatisYazAsync(musteriId, 100m, 0m, Gun(8, 1));
        await ortam.SatisYazAsync(musteriId, 200m, 0m, Gun(10, 20));
        await ortam.SatisYazAsync(musteriId, 50m, 50m, Gun(12, 20));
        await ortam.SatisYazAsync(musteriId, 80m, 30m, Gun(12, 20));
        await ortam.SatisYazAsync(musteriId, 40m, 0m, Gun(11, 1), iptalZamani: Gun(11, 2));
        await ortam.CariHareketYazAsync(
            CariHareketTuru.Alacak, 120m, $"tahsilat:{Guid.CreateVersion7()}", Dun, musteriId);
        await ortam.CariHareketYazAsync(
            CariHareketTuru.Alacak, 25m, $"tahsilat:{Guid.CreateVersion7()}", Dun, musteriId, tersle: true);

        var satir = Assert.Single(await CariSatirlarAsync(ortam, belirtec));

        Assert.Equal(musteriId, satir.GetProperty("musteriId").GetGuid());
        ParaKontrol(satir.GetProperty("borcToplam"), 495m);
        ParaKontrol(satir.GetProperty("alacakToplam"), 265m);
        ParaKontrol(satir.GetProperty("netBakiye"), 230m);
        AcikBorcKontrol(satir, vadesiGelmemis: 50m, gecikme31Ve60: 180m);
    }

    [Fact]
    public async Task CariBakiye_VadesizVeVadeliKarisik_KayitGunuVeVadeyeGoreKapanir()
    {
        // Vadesiz borc sirasina kayit gunuyle girer. Sira: vadesiz 25
        // (01.10) · 60 (vade 20.10, 70 gun) · vadesiz 15 (01.12) ·
        // 40 (vade 20.12, 9 gun). Tahsilat 30 → 25'i kapatir, 60'tan 5.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.karisik");
        var musteriId = await ortam.MusteriKurAsync("Karisik Market", vadeGunu: 30);
        await ortam.SatisYazAsync(musteriId, 40m, 0m, Gun(11, 20));
        await ortam.SatisYazAsync(musteriId, 60m, 0m, Gun(9, 20));
        await ortam.CariHareketYazAsync(CariHareketTuru.Borc, 25m, "k-1", Gun(10, 1), musteriId);
        await ortam.CariHareketYazAsync(CariHareketTuru.Borc, 15m, "k-2", Gun(12, 1), musteriId);
        await ortam.CariHareketYazAsync(
            CariHareketTuru.Alacak, 30m, $"tahsilat:{Guid.CreateVersion7()}", Dun, musteriId);

        var satir = Assert.Single(await CariSatirlarAsync(ortam, belirtec));

        ParaKontrol(satir.GetProperty("netBakiye"), 110m);
        AcikBorcKontrol(satir, vadesiz: 15m, gecikme1Ve30: 40m, gecikme61Ve90: 55m);
    }

    [Fact]
    public async Task CariBakiye_KapidaOdenenTeslimat_EskiBorcuKapatmaz()
    {
        // Teslimat borcu ve kapidaki odeme ayni teslimat kimligini
        // tasir; gecikmis 100 borc acik kalir.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.teslimat");
        var musteriId = await ortam.MusteriKurAsync("Teslimat Musterisi", vadeGunu: 30);
        await ortam.SatisYazAsync(musteriId, 100m, 0m, Gun(8, 1));
        await ortam.TeslimatTahsilatiYazAsync(musteriId, 70m, Dun);

        var satir = Assert.Single(await CariSatirlarAsync(ortam, belirtec));

        ParaKontrol(satir.GetProperty("netBakiye"), 100m);
        AcikBorcKontrol(satir, gecikme90Uzeri: 100m);
    }

    [Fact]
    public async Task CariBakiye_BorcuTerslenmisSatisinOdemesi_EnEskiBorcaGecer()
    {
        // Yalniz satis borcu terslenir, 50 pesin odeme kalir: kapatacagi
        // kendi borcu olmadigi icin eski 80 borctan dusulur.
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.ters");
        var musteriId = await ortam.MusteriKurAsync("Ters Musterisi", vadeGunu: 30);
        await ortam.SatisYazAsync(musteriId, 80m, 0m, Gun(8, 1));
        var satisId = Guid.CreateVersion7();
        await ortam.CariHareketYazAsync(
            CariHareketTuru.Borc, 50m, $"satis-cari:{satisId}:borc", Dun, musteriId, tersle: true);
        await ortam.CariHareketYazAsync(
            CariHareketTuru.Alacak, 50m, $"satis-cari:{satisId}:tahsilat:1", Dun, musteriId);

        var satir = Assert.Single(await CariSatirlarAsync(ortam, belirtec));

        ParaKontrol(satir.GetProperty("netBakiye"), 30m);
        AcikBorcKontrol(satir, gecikme90Uzeri: 30m);
    }

    [Fact]
    public async Task CariBakiye_VadesizVeFazlaOdeme_AyriGosterilirVeSayfalanir()
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.sayfa");
        var vadesiz = await ortam.MusteriKurAsync("Vadesiz Bufe", vadeGunu: null);
        var fazlaOdeyen = await ortam.MusteriKurAsync("Fazla Odeyen", vadeGunu: null);
        await ortam.CariHareketYazAsync(CariHareketTuru.Borc, 60m, "v-1", Gun(8, 1), vadesiz);
        await ortam.CariHareketYazAsync(CariHareketTuru.Borc, 10m, "f-1", Gun(8, 1), fazlaOdeyen);
        await ortam.CariHareketYazAsync(CariHareketTuru.Alacak, 35m, "f-2", Dun, fazlaOdeyen);

        using var yanit = await ortam.IstekAsync(
            HttpMethod.Get, CariYolu + "?page=1&pageSize=1", belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        var govde = await GovdeAsync(yanit);
        Assert.Equal(Simdi, govde.GetProperty("uretilmeZamani").GetDateTimeOffset());
        Assert.Equal(Dun, govde.GetProperty("kaynakVersiyon").GetDateTimeOffset());
        Assert.Equal("2026-12-29", govde.GetProperty("hesapGunu").GetString());
        Assert.Equal(2, govde.GetProperty("pagination").GetProperty("totalItems").GetInt32());
        var ilk = Assert.Single(govde.GetProperty("data").EnumerateArray());
        Assert.Equal(vadesiz, ilk.GetProperty("musteriId").GetGuid());
        AcikBorcKontrol(ilk, vadesiz: 60m);

        var ikinci = Assert.Single(await CariSatirlarAsync(ortam, belirtec, "?page=2&pageSize=1"));
        Assert.Equal(fazlaOdeyen, ikinci.GetProperty("musteriId").GetGuid());
        ParaKontrol(ikinci.GetProperty("netBakiye"), -25m);
        AcikBorcKontrol(ikinci);
    }

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?pageSize=0")]
    [InlineData("?pageSize=101")]
    [InlineData("?page=2147483647&pageSize=100")]
    public async Task CariBakiye_GecersizSayfa_DogrulamaHatasi(string sorgu)
    {
        await using var ortam = await OrtamOlusturAsync();
        var belirtec = await ortam.KullaniciOturumuAcAsync("finans.sayfa.gecersiz");

        using var yanit = await ortam.IstekAsync(HttpMethod.Get, CariYolu + sorgu, belirtec);

        Assert.Equal(HttpStatusCode.BadRequest, yanit.StatusCode);
    }

    [Theory]
    [InlineData(KasaAralik)]
    [InlineData(CariYolu)]
    public async Task Rapor_BeltecsizVeOperator_KararliRet(string yol)
    {
        await using var ortam = await OrtamOlusturAsync();

        using var beltecsiz = await ortam.IstekAsync(HttpMethod.Get, yol, null);
        Assert.Equal(HttpStatusCode.Unauthorized, beltecsiz.StatusCode);

        await ortam.OperatorEkleAsync("finans.operator");
        var operatorBelirtec = await ortam.OperatorOturumuAcAsync("finans.operator");
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, yol, operatorBelirtec);
        Assert.Equal(HttpStatusCode.Forbidden, yanit.StatusCode);
    }

    [Theory]
    [InlineData(KasaAralik)]
    [InlineData(CariYolu)]
    public async Task Rapor_BaskaTenantVerisi_Sizmaz(string yol)
    {
        // INV-TEN-001/004: veri yalniz ilk tenant'ta; ikinci tenant
        // kaynak bulamaz.
        await using var ortam = await OrtamOlusturAsync();
        var ilkBelirtec = await ortam.KullaniciOturumuAcAsync("finans.ilk");
        await ortam.IkiGunlukKasaKurAsync();
        await ortam.CariHareketYazAsync(CariHareketTuru.Borc, 10m, "ilk-tenant-borc", Dun);
        var (ikinciId, ikinciDize, ikinciBaglam) = await ortam.IkinciTenantKurAsync();
        var ikinciBelirtec = await ortam.KullaniciOturumuAcAsync("finans.ikinci", ikinciId);
        await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(ikinciDize).Options,
            ikinciBaglam))
        {
            ops.Isletmeler.Add(Isletme.Olustur("Ikinci Bayii", Simdi));
            await ops.SaveChangesAsync();
        }

        using var ilk = await ortam.IstekAsync(HttpMethod.Get, yol, ilkBelirtec);
        using var ikinci = await ortam.IstekAsync(HttpMethod.Get, yol, ikinciBelirtec);

        Assert.Equal(HttpStatusCode.OK, ilk.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ikinci.StatusCode);
    }

    private static DateTimeOffset Gun(int ay, int gun) => new(2026, ay, gun, 9, 0, 0, TimeSpan.Zero);

    private static async Task<JsonElement[]> CariSatirlarAsync(
        Ortam ortam, string belirtec, string sorgu = "")
    {
        using var yanit = await ortam.IstekAsync(HttpMethod.Get, CariYolu + sorgu, belirtec);
        Assert.Equal(HttpStatusCode.OK, yanit.StatusCode);
        return (await GovdeAsync(yanit)).GetProperty("data").EnumerateArray().ToArray();
    }

    // Alti kovanin tamami denetlenir ve toplam acik borca esittir:
    // dilimler + vadesiz = max(0, netBakiye).
    private static void AcikBorcKontrol(
        JsonElement satir,
        decimal vadesiz = 0m,
        decimal vadesiGelmemis = 0m,
        decimal gecikme1Ve30 = 0m,
        decimal gecikme31Ve60 = 0m,
        decimal gecikme61Ve90 = 0m,
        decimal gecikme90Uzeri = 0m)
    {
        var acik = satir.GetProperty("acikBorc");
        ParaKontrol(acik.GetProperty("vadesiz"), vadesiz);
        ParaKontrol(acik.GetProperty("vadesiGelmemis"), vadesiGelmemis);
        ParaKontrol(acik.GetProperty("gecikme1Ve30"), gecikme1Ve30);
        ParaKontrol(acik.GetProperty("gecikme31Ve60"), gecikme31Ve60);
        ParaKontrol(acik.GetProperty("gecikme61Ve90"), gecikme61Ve90);
        ParaKontrol(acik.GetProperty("gecikme90Uzeri"), gecikme90Uzeri);
        var net = decimal.Parse(
            satir.GetProperty("netBakiye").GetProperty("tutar").GetString()!,
            CultureInfo.InvariantCulture);
        Assert.Equal(
            Math.Max(0m, net),
            vadesiz + vadesiGelmemis + gecikme1Ve30 + gecikme31Ve60 + gecikme61Ve90 + gecikme90Uzeri);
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

        private Guid? _cariIsletmeId;

        private async Task<Guid> CariIsletmeAsync()
        {
            if (_cariIsletmeId is null)
            {
                var hazirlik = await TenantHazirlaAsync();
                await using var ops = new TenantOperationsTenantVeritabaniBaglami(
                    new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                        .UseNpgsql(hazirlik.TenantDize).Options,
                    hazirlik.TenantBaglami);
                _cariIsletmeId = await ops.Isletmeler.Select(i => (Guid?)i.Id).SingleOrDefaultAsync()
                    ?? await IsletmeKurAsync();
            }

            return _cariIsletmeId.Value;
        }

        private static AccountingTenantVeritabaniBaglami AccountingBaglami(TenantHazirligi hazirlik) =>
            new(
                new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                    .UseNpgsql(hazirlik.TenantDize).Options,
                hazirlik.TenantBaglami);

        public async Task<Guid> MusteriKurAsync(string ad, int? vadeGunu)
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletmeId = await CariIsletmeAsync();
            var musteri = Musteri.Olustur(isletmeId, MusteriTuru.Ticari, ad, null, null, Simdi);
            await using (var customers = new CustomersTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                    .UseNpgsql(hazirlik.TenantDize).Options,
                hazirlik.TenantBaglami))
            {
                customers.Musteriler.Add(musteri);
                await customers.SaveChangesAsync();
            }

            await using var accounting = AccountingBaglami(hazirlik);
            accounting.MusteriKrediSartlari.Add(
                MusteriKrediSarti.Olustur(isletmeId, musteri.Id, null, vadeGunu, Simdi));
            await accounting.SaveChangesAsync();
            return musteri.Id;
        }

        // Gercek satis posting yolu: brut borc + ayni satisin pesin
        // tahsilati; iptal verilirse satisin tersi de yazilir.
        public async Task SatisYazAsync(
            Guid musteriId, decimal toplam, decimal pesin, DateTimeOffset zaman,
            DateTimeOffset? iptalZamani = null)
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletmeId = await CariIsletmeAsync();
            var satisId = Guid.CreateVersion7();
            var posting = new CariSatisPostingSozlesmeUyarlayici(hazirlik.TenantBaglami);
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await posting.SatisPostingYazAsync(
                baglanti, islem, isletmeId, musteriId, satisId, "SAT-1", toplam,
                pesin > 0m ? [new CariTahsilatSatiri(1, pesin)] : [],
                krediLimitAsimiReddedilir: false, zaman);
            if (iptalZamani is { } iptal)
            {
                await posting.SatisTersPostingYazAsync(
                    baglanti, islem, isletmeId, musteriId, satisId, iptal);
            }

            await islem.CommitAsync();
        }

        public async Task CariHareketYazAsync(
            CariHareketTuru turu, decimal tutar, string anahtar, DateTimeOffset zaman,
            Guid? musteriId = null, bool tersle = false)
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletmeId = await CariIsletmeAsync();
            var musteri = musteriId ?? await MusteriKurAsync("Tek Musteri", vadeGunu: null);
            await using var accounting = AccountingBaglami(hazirlik);
            var hareket = CariHareket.Olustur(
                isletmeId, musteri, turu, tutar, null, null, anahtar, zaman);
            accounting.CariHareketler.Add(hareket);
            await accounting.SaveChangesAsync();
            if (tersle)
            {
                accounting.CariHareketler.Add(
                    CariHareket.TersKayitOlustur(hareket, $"{anahtar}:ters", zaman));
                await accounting.SaveChangesAsync();
            }
        }

        // Gercek teslimat posting yolu: borc + kapida tam odeme.
        public async Task TeslimatTahsilatiYazAsync(
            Guid musteriId, decimal toplam, DateTimeOffset zaman)
        {
            var hazirlik = await TenantHazirlaAsync();
            var isletmeId = await CariIsletmeAsync();
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await new TeslimatTahsilatSozlesmeUyarlayici(hazirlik.TenantBaglami).TeslimatTahsilatYazAsync(
                baglanti, islem, isletmeId, musteriId, Guid.CreateVersion7(), "TES-1", toplam,
                [new CariTahsilatSatiri(1, toplam)], krediLimitAsimiReddedilir: false, zaman);
            await islem.CommitAsync();
        }

        private static async Task<(Guid IsletmeId, Guid KasaId, Guid VardiyaId)> AcikKasaKurAsync(
            TenantHazirligi hazirlik)
        {
            var isletme = Isletme.Olustur("Bayii", Dun);
            var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Dun);
            await using (var ops = new TenantOperationsTenantVeritabaniBaglami(
                new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                    .UseNpgsql(hazirlik.TenantDize).Options,
                hazirlik.TenantBaglami))
            {
                ops.Isletmeler.Add(isletme);
                ops.Subeler.Add(sube);
                ops.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Dun));
                await ops.SaveChangesAsync();
            }

            await using var accounting = AccountingBaglami(hazirlik);
            var servis = new KasaServisi(accounting);
            var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Dun);
            var vardiya = await servis.KasaAcisAsync(
                isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Dun);
            return (isletme.Id, kasa.Id, vardiya.Id);
        }

        // Dun: 100 acilis + 50 banka, sayim 98; fark onaylanir ve gun
        // kapanir. Bugun: 40 acilis, sayim 40, kapanis yok.
        public async Task KapaliVeSayilmisGunKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var (isletmeId, kasaId, vardiyaId) = await AcikKasaKurAsync(hazirlik);
            var gunSonu = new GunSonuSozlesmeUyarlayici();
            var dun = KasaHareket.IsGunuTuret(Dun);
            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using (var islem = await baglanti.BeginTransactionAsync())
            {
                await new KasaHareketSozlesmeUyarlayici(hazirlik.TenantBaglami).SatisTahsilatYazAsync(
                    baglanti, islem, isletmeId, kasaId, vardiyaId, 50m, "Banka", "SAT-1",
                    "kasa-satis:s1:1", Dun);
                await gunSonu.SayimYazAsync(
                    baglanti, islem, isletmeId, kasaId, dun, 98m, Guid.CreateVersion7());
                await gunSonu.FarkOnaylaAsync(
                    baglanti, islem, isletmeId, kasaId, dun, Guid.CreateVersion7());
                await islem.CommitAsync();
            }

            await using (var accounting = AccountingBaglami(hazirlik))
            {
                await new KasaServisi(accounting).KasaAcisAsync(
                    isletmeId, kasaId, 40m, Guid.CreateVersion7(), "acis-2", Simdi);
            }

            await using var bugunIslem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, bugunIslem, isletmeId, kasaId, KasaHareket.IsGunuTuret(Simdi), 40m,
                Guid.CreateVersion7());
            await bugunIslem.CommitAsync();
        }

        // Dun: 100 acilis + 30 nakit + 70 kart - 20 gider, sayim 108
        // (fark onayi bekler). Bugun: dunku kartin duzeltmesi.
        public async Task<Guid> IkiGunlukKasaKurAsync()
        {
            var hazirlik = await TenantHazirlaAsync();
            var (isletmeId, kasaId, vardiyaId) = await AcikKasaKurAsync(hazirlik);
            var hareket = new KasaHareketSozlesmeUyarlayici(hazirlik.TenantBaglami);

            await using var baglanti = new NpgsqlConnection(hazirlik.TenantDize);
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await hareket.SatisTahsilatYazAsync(
                baglanti, islem, isletmeId, kasaId, vardiyaId, 30m, "Nakit", "SAT-1",
                "kasa-satis:s1:1", Dun);
            await hareket.SatisTahsilatYazAsync(
                baglanti, islem, isletmeId, kasaId, vardiyaId, 70m, "Kart", "SAT-1",
                "kasa-satis:s1:2", Dun);
            await hareket.GiderOdemeYazAsync(
                baglanti, islem, isletmeId, kasaId, vardiyaId, 20m, null, null, "gider-1", Dun);
            await using var kartKomut = new NpgsqlCommand(
                "SELECT id FROM tup.kasa_hareket WHERE idempotency_key = 'kasa-satis:s1:2'",
                baglanti, islem);
            var kartId = (Guid)(await kartKomut.ExecuteScalarAsync())!;
            await hareket.DuzeltmeKaydiYazAsync(
                baglanti, islem, isletmeId, kartId, "DUZ-1", "yanlis kart cekimi",
                "duzeltme-1", Simdi);
            await islem.CommitAsync();

            // Sayim uyarlayicisi duvar saatini damgalar; kaynakVersiyon
            // beklentisi kaymasin diye kayit sabit zamanla yazilir.
            await using var accounting = AccountingBaglami(hazirlik);
            accounting.GunSonuler.Add(GunSonu.SayimKaydiOlustur(
                isletmeId, kasaId, KasaHareket.IsGunuTuret(Dun), sayilanTutar: 108m,
                beklenenTutar: 110m, Guid.CreateVersion7(), farkOnayiZorunlu: true, Dun));
            await accounting.SaveChangesAsync();
            return kasaId;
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
