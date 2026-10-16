using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-60: dogrulanmis tenant baglaminin Master metadata'si provider cagrisindan once sunucuda dogrulanir.
// Kabul icin normallestirme yapilmaz; hata sinifi guvenlidir ve sunucu, referans veya kullanici tasimaz.
public sealed class TenantVeritabaniMetadataDogrulamaTests
{
    private const string Sunucu = "pg-tenant-01.test.invalid";
    private const int Port = 5432;
    private const string VeritabaniAdi = "tenant_db_01";
    private const string KullaniciAdi = "tenant_kullanici_01";

    private static readonly TenantVeritabaniSunucuIzinListesi IzinListesi = new([$"{Sunucu}:{Port}"]);

    [Fact]
    public void GecerliMetadata_DegerleriDegistirmedenKabulEdilir()
    {
        var baglam = BaglamOlustur();

        var metadata = Dogrula(baglam);

        Assert.Equal(baglam.TenantId, metadata.TenantId);
        Assert.Equal(Sunucu, metadata.Sunucu);
        Assert.Equal(Port, metadata.Port);
        Assert.Equal(VeritabaniAdi, metadata.VeritabaniAdi);
        Assert.Equal(KullaniciAdi, metadata.KullaniciAdi);
        Assert.Equal($"tenants/{baglam.TenantId:D}/db", metadata.SecretReferansi);
        Assert.DoesNotContain(Sunucu, metadata.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("_")]
    [InlineData("tenant_db_01")]
    [InlineData("abcdefghijklmnopqrstuvwxyz_0123456789_abcdefghijklmnopqrstuvwxy")]
    public void KimlikAdi_SinirIcindeKabulEdilir(string ad)
    {
        var baglam = BaglamOlustur();

        var metadata = Dogrula(baglam, veritabaniAdi: ad, kullaniciAdi: ad);

        Assert.Equal(ad, metadata.VeritabaniAdi);
        Assert.Equal(ad, metadata.KullaniciAdi);
    }

    [Fact]
    public void KayitYoksa_KayitYokSinifiyla_Reddedilir()
    {
        var hata = Assert.Throws<TenantVeritabaniMetadataHatasi>(() =>
            TenantVeritabaniMetadataOkuyucu.Dogrula(BaglamOlustur(), satir: null, IzinListesi));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.KayitYok, hata.Sinif);
    }

    [Fact]
    public void TumMetadataBossa_MetadataYokSinifiyla_Reddedilir()
    {
        var baglam = BaglamOlustur();

        var hata = Reddet(() => TenantVeritabaniMetadataOkuyucu.Dogrula(
            baglam,
            new TenantVeritabaniMetadataSatiri(baglam.TenantId, null, null, null, null, null),
            IzinListesi));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataYok, hata.Sinif);
    }

    [Theory]
    [InlineData("sunucu")]
    [InlineData("port")]
    [InlineData("veritabani_adi")]
    [InlineData("kullanici_adi")]
    [InlineData("secret_referansi")]
    public void KismiMetadata_GecersizSinifiyla_Reddedilir(string bosAlan)
    {
        var baglam = BaglamOlustur();
        var satir = new TenantVeritabaniMetadataSatiri(
            baglam.TenantId,
            bosAlan == "sunucu" ? null : Sunucu,
            bosAlan == "port" ? null : Port,
            bosAlan == "veritabani_adi" ? null : VeritabaniAdi,
            bosAlan == "kullanici_adi" ? null : KullaniciAdi,
            bosAlan == "secret_referansi" ? null : SecretReferansi(baglam.TenantId));

        var hata = Reddet(() => TenantVeritabaniMetadataOkuyucu.Dogrula(baglam, satir, IzinListesi));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, hata.Sinif);
    }

    [Fact]
    public void BaskaTenantinSatiri_GecersizSinifiyla_Reddedilir()
    {
        var baglam = BaglamOlustur();
        var baskaTenant = Guid.CreateVersion7();
        var satir = new TenantVeritabaniMetadataSatiri(
            baskaTenant, Sunucu, Port, VeritabaniAdi, KullaniciAdi, SecretReferansi(baskaTenant));

        var hata = Reddet(() => TenantVeritabaniMetadataOkuyucu.Dogrula(baglam, satir, IzinListesi));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, hata.Sinif);
    }

    // {0} dogrulanmis tenant kimliginin kucuk harf D bicimidir.
    [Theory]
    [InlineData("tenants/{0}/db/")]
    [InlineData("tenants/{0}/parola")]
    [InlineData(" tenants/{0}/db")]
    [InlineData("tenants/{0}/db ")]
    [InlineData("tenants/{0}/db\n")]
    [InlineData("Tenants/{0}/db")]
    [InlineData("tenants//{0}/db")]
    [InlineData("tenants/{{{0}}}/db")]
    [InlineData("tenants/{0}")]
    [InlineData("")]
    public void SecretReferansi_BireBirDegilse_Reddedilir(string bicim)
    {
        var baglam = BaglamOlustur();

        var hata = Reddet(() => Dogrula(
            baglam,
            secretReferansi: string.Format(CultureInfo.InvariantCulture, bicim, baglam.TenantId.ToString("D"))));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, hata.Sinif);
    }

    [Theory]
    [InlineData("D-UPPER")]
    [InlineData("N")]
    [InlineData("B")]
    [InlineData("BASKA")]
    public void SecretReferansi_TenantKimligiFarkliBicimdeVeyaBaskaTenantinsa_Reddedilir(string bicim)
    {
        var baglam = BaglamOlustur();
        var kimlik = bicim switch
        {
            "D-UPPER" => baglam.TenantId.ToString("D").ToUpperInvariant(),
            "BASKA" => Guid.CreateVersion7().ToString("D"),
            _ => baglam.TenantId.ToString(bicim),
        };

        var hata = Reddet(() => Dogrula(baglam, secretReferansi: $"tenants/{kimlik}/db"));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, hata.Sinif);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5432)]
    [InlineData(65536)]
    public void Port_AralikDisindaysa_Reddedilir(int port)
    {
        var hata = Reddet(() => Dogrula(BaglamOlustur(), port: port));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, hata.Sinif);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Tenant_db")]
    [InlineData("1tenant")]
    [InlineData("tenant-db")]
    [InlineData("tenant db")]
    [InlineData(" tenant_db")]
    [InlineData("tenant_db ")]
    [InlineData("tenant_db\n")]
    [InlineData("tenant\u0000db")]
    [InlineData("tenant_dı")]
    [InlineData("tenant_dbİ")]
    [InlineData("tenant.db")]
    [InlineData("\"tenant_db\"")]
    [InlineData("abcdefghijklmnopqrstuvwxyz_0123456789_abcdefghijklmnopqrstuvwxyz")]
    public void KimlikAdi_GecersizseHerIkiAlandaReddedilir(string ad)
    {
        var veritabaniHatasi = Reddet(() => Dogrula(BaglamOlustur(), veritabaniAdi: ad));
        var kullaniciHatasi = Reddet(() => Dogrula(BaglamOlustur(), kullaniciAdi: ad));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, veritabaniHatasi.Sinif);
        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz, kullaniciHatasi.Sinif);
    }

    // Izin listesi yalniz kanonik "host:port" girdisiyle birebir eslesir; hicbir varyant normallestirilmez.
    [Theory]
    [InlineData("PG-TENANT-01.test.invalid", 5432)]
    [InlineData("pg-tenant-01.test.invalid.", 5432)]
    [InlineData(" pg-tenant-01.test.invalid", 5432)]
    [InlineData("pg-tenant-01.test.invalid ", 5432)]
    [InlineData("pg-tenant-01.test.invalid\t", 5432)]
    [InlineData("pg-tenant-01.test.invalid\u0000", 5432)]
    [InlineData("pg-tenant-01.test.invalid:5432", 5432)]
    [InlineData("postgres://pg-tenant-01.test.invalid", 5432)]
    [InlineData("kullanici:parola@pg-tenant-01.test.invalid", 5432)]
    [InlineData("kullanici@pg-tenant-01.test.invalid", 5432)]
    [InlineData("pg-tenant-01.test.invalid/tenant_db_01", 5432)]
    [InlineData("pg-tenant-02.test.invalid", 5432)]
    [InlineData("pg-tenant-01.test.invalid", 5433)]
    [InlineData("", 5432)]
    public void Sunucu_IzinListesindeBirebirYoksa_IzinliDegilSinifiyla_Reddedilir(string sunucu, int port)
    {
        var hata = Reddet(() => Dogrula(BaglamOlustur(), sunucu: sunucu, port: port));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.SunucuIzinliDegil, hata.Sinif);
    }

    [Theory]
    [InlineData("pg-tenant-01.test.invalid:5432", "pg-tenant-01.test.invalid", 5432)]
    [InlineData("10.0.0.5:6432", "10.0.0.5", 6432)]
    [InlineData("0.0.0.0:5432", "0.0.0.0", 5432)]
    [InlineData("255.255.255.255:5432", "255.255.255.255", 5432)]
    [InlineData("localhost:1", "localhost", 1)]
    [InlineData("db:65535", "db", 65535)]
    [InlineData("db1.v2:5432", "db1.v2", 5432)]
    [InlineData("[::1]:5432", "::1", 5432)]
    [InlineData("[2001:db8::5]:5432", "2001:db8::5", 5432)]
    [InlineData("[fe80::1]:6432", "fe80::1", 6432)]
    public void IzinListesi_KanonikGirdiyiKabulEder(string girdi, string sunucu, int port)
    {
        var liste = new TenantVeritabaniSunucuIzinListesi([girdi]);

        Assert.True(liste.IzinliMi(sunucu, port));
    }

    [Theory]
    [InlineData("[::1]")]
    [InlineData("0:0:0:0:0:0:0:1")]
    [InlineData("::0001")]
    [InlineData("::1]:5432:[::1")]
    [InlineData("2001:DB8::5")]
    [InlineData("2001:0db8::5")]
    [InlineData("2001:db8:0:0:0:0:0:5")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("10.0.0.5")]
    public void IzinListesi_Ipv6Eslesmesi_BirebirdirNormallestirmez(string sunucu)
    {
        var liste = new TenantVeritabaniSunucuIzinListesi(["[::1]:5432", "[2001:db8::5]:5432"]);

        Assert.False(liste.IzinliMi(sunucu, 5432));
    }

    [Theory]
    [InlineData("10.0.0.05")]
    [InlineData("010.0.0.5")]
    [InlineData("10.0.5")]
    [InlineData("167772165")]
    [InlineData("0x0a.0.0.5")]
    [InlineData("::ffff:10.0.0.5")]
    [InlineData("[10.0.0.5]")]
    public void IzinListesi_Ipv4Eslesmesi_BirebirdirNormallestirmez(string sunucu)
    {
        var liste = new TenantVeritabaniSunucuIzinListesi(["10.0.0.5:5432"]);

        Assert.False(liste.IzinliMi(sunucu, 5432));
    }

    [Theory]
    [InlineData("")]
    [InlineData("pg-tenant-01.test.invalid")]
    [InlineData("pg-tenant-01.test.invalid:")]
    [InlineData(":5432")]
    [InlineData("PG-tenant-01.test.invalid:5432")]
    [InlineData("pg-tenant-01.test.invalid.:5432")]
    [InlineData(" pg-tenant-01.test.invalid:5432")]
    [InlineData("pg-tenant-01.test.invalid:5432 ")]
    [InlineData("pg-tenant-01.test.invalid:5432\n")]
    [InlineData("pg-tenant-01.test.invalid:05432")]
    [InlineData("pg-tenant-01.test.invalid:0")]
    [InlineData("pg-tenant-01.test.invalid:65536")]
    [InlineData("pg-tenant-01.test.invalid:+5432")]
    [InlineData("pg-tenant-01.test.invalid:5432:5432")]
    [InlineData("postgres://pg-tenant-01.test.invalid:5432")]
    [InlineData("kullanici@pg-tenant-01.test.invalid:5432")]
    [InlineData("-pg.test.invalid:5432")]
    [InlineData("pg-.test.invalid:5432")]
    [InlineData("pg..test.invalid:5432")]
    [InlineData("pg_tenant.test.invalid:5432")]
    [InlineData("999.999.999.999:5432")]
    [InlineData("256.0.0.1:5432")]
    [InlineData("10.0.0.256:5432")]
    [InlineData("10.0.0.05:5432")]
    [InlineData("010.0.0.5:5432")]
    [InlineData("10.0.5:5432")]
    [InlineData("10.5:5432")]
    [InlineData("167772165:5432")]
    [InlineData("0x0a.0.0.5:5432")]
    [InlineData("0x0a000005:5432")]
    [InlineData("10.0.0.5.6:5432")]
    [InlineData("db.123:5432")]
    [InlineData("::1:5432")]
    [InlineData("[::1]")]
    [InlineData("[::1]:")]
    [InlineData("[::1]:05432")]
    [InlineData("[::1]:65536")]
    [InlineData("[]:5432")]
    [InlineData("[:]:5432")]
    [InlineData("[::1:5432")]
    [InlineData("::1]:5432")]
    [InlineData("[[::1]]:5432")]
    [InlineData("[::1] :5432")]
    [InlineData("[ ::1]:5432")]
    [InlineData("[0:0:0:0:0:0:0:1]:5432")]
    [InlineData("[::0001]:5432")]
    [InlineData("[2001:DB8::5]:5432")]
    [InlineData("[2001:Db8::5]:5432")]
    [InlineData("[2001:0db8::5]:5432")]
    [InlineData("[2001:db8:0:0:0:0:0:5]:5432")]
    [InlineData("[fe80::1%1]:5432")]
    [InlineData("[fe80::1%eth0]:5432")]
    [InlineData("[fe80::1%25eth0]:5432")]
    [InlineData("[::ffff:10.0.0.5]:5432")]
    [InlineData("[::ffff:a00:5]:5432")]
    [InlineData("[10.0.0.5]:5432")]
    [InlineData("[pg-tenant-01.test.invalid]:5432")]
    [InlineData("[::1]:5432:5432")]
    public void IzinListesi_KanonikOlmayanGirdiyi_DegeriSizdirmadanReddeder(string girdi)
    {
        var hata = Assert.Throws<ArgumentException>(() => new TenantVeritabaniSunucuIzinListesi([girdi]));

        if (girdi.Length > 0)
        {
            Assert.DoesNotContain(girdi, hata.ToString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Hata_SunucuReferansVeKullaniciTasimaz()
    {
        var baglam = BaglamOlustur();
        const string sizmamasiGereken = "sizinti-sunucu.test.invalid";

        var hatalar = new[]
        {
            Reddet(() => Dogrula(baglam, sunucu: sizmamasiGereken)),
            Reddet(() => Dogrula(baglam, kullaniciAdi: "Sizinti_Kullanici")),
            Reddet(() => Dogrula(baglam, secretReferansi: "tenants/sizinti/db")),
        };

        Assert.All(hatalar, hata =>
        {
            var metin = hata.ToString();
            Assert.DoesNotContain(sizmamasiGereken, metin, StringComparison.Ordinal);
            Assert.DoesNotContain("Sizinti_Kullanici", metin, StringComparison.Ordinal);
            Assert.DoesNotContain("tenants/", metin, StringComparison.Ordinal);
            Assert.DoesNotContain(baglam.TenantId.ToString("D"), metin, StringComparison.Ordinal);
            Assert.Null(hata.InnerException);
            Assert.Empty(hata.Data);
        });
    }

    internal static DogrulanmisTenantBaglami BaglamOlustur() => SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

    internal static string SecretReferansi(Guid tenantId) => $"tenants/{tenantId:D}/db";

    private static TenantVeritabaniMetadatasi Dogrula(
        DogrulanmisTenantBaglami baglam,
        string sunucu = Sunucu,
        int port = Port,
        string veritabaniAdi = VeritabaniAdi,
        string kullaniciAdi = KullaniciAdi,
        string? secretReferansi = null) =>
        TenantVeritabaniMetadataOkuyucu.Dogrula(
            baglam,
            new TenantVeritabaniMetadataSatiri(
                baglam.TenantId,
                sunucu,
                port,
                veritabaniAdi,
                kullaniciAdi,
                secretReferansi ?? SecretReferansi(baglam.TenantId)),
            IzinListesi);

    private static TenantVeritabaniMetadataHatasi Reddet(Func<TenantVeritabaniMetadatasi> dogrulama) =>
        Assert.Throws<TenantVeritabaniMetadataHatasi>(() => dogrulama());
}

// Master sorgusu yalniz dogrulanmis baglamin TenantId'siyle secer; baska tenant'in satiri okunmaz.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantVeritabaniMetadataOkuyucuTests(PostgreSqlKonteyneri postgreSql)
{
    private const string Sunucu = "pg-tenant-01.test.invalid";
    private static readonly TenantVeritabaniSunucuIzinListesi IzinListesi = new([$"{Sunucu}:5432"]);

    [Fact]
    public void UrunMetadataSiniri_YalnizTenancyRuntimeKimliginiKabulEder()
    {
        var hata = Assert.Throws<ArgumentException>(() => new TenantVeritabaniMetadataSaglayicisi(
            "Host=localhost;Database=synthetic;Username=bootstrap;Password=sentinel-parola",
            [$"{Sunucu}:5432"]));

        Assert.DoesNotContain("sentinel-parola", hata.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UrunMetadataSiniri_GercekTenancyRuntimeIleYalnizBaglaminSatiriniOkur()
    {
        var adminDizesi = await GocUygulanmisVeritabaniAsync();
        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(adminDizesi);
        var (tenantA, veritabaniA) = await TenantEkleAsync(adminDizesi);
        var (tenantB, veritabaniB) = await TenantEkleAsync(adminDizesi);
        await MetadataYazAsync(adminDizesi, veritabaniA, Sunucu, "tenant_a_db", "tenant_a_kullanici");
        await MetadataYazAsync(adminDizesi, veritabaniB, Sunucu, "tenant_b_db", "tenant_b_kullanici");
        var dize = postgreSql.TenancyRuntimeBaglantiDizesi(adminDizesi);
        var saglayici = new TenantVeritabaniMetadataSaglayicisi(dize, [$"{Sunucu}:5432"]);

        var metadata = await saglayici.OkuAsync(SentetikTenantBaglamiCozucu.Coz(tenantA));

        Assert.Equal(tenantA.Id, metadata.TenantId);
        Assert.Equal("tenant_a_db", metadata.VeritabaniAdi);
        Assert.NotEqual("tenant_b_db", metadata.VeritabaniAdi);
    }

    [Fact]
    public async Task GecerliMetadata_YalnizBaglaminTenantSatirindanOkunur()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var (tenantA, veritabaniA) = await TenantEkleAsync(baglantiDizesi);
        var (tenantB, veritabaniB) = await TenantEkleAsync(baglantiDizesi);
        await MetadataYazAsync(baglantiDizesi, veritabaniA, Sunucu, "tenant_a_db", "tenant_a_kullanici");
        await MetadataYazAsync(baglantiDizesi, veritabaniB, Sunucu, "tenant_b_db", "tenant_b_kullanici");

        var metadata = await OkuAsync(baglantiDizesi, tenantA);

        Assert.Equal(tenantA.Id, metadata.TenantId);
        Assert.Equal(Sunucu, metadata.Sunucu);
        Assert.Equal(5432, metadata.Port);
        Assert.Equal("tenant_a_db", metadata.VeritabaniAdi);
        Assert.Equal("tenant_a_kullanici", metadata.KullaniciAdi);
        Assert.Equal($"tenants/{tenantA.Id:D}/db", metadata.SecretReferansi);
        Assert.Equal("tenant_b_db", (await OkuAsync(baglantiDizesi, tenantB)).VeritabaniAdi);
    }

    [Fact]
    public async Task TenantVeritabaniKaydiYoksa_KayitYokSinifiyla_Reddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        await KaydetAsync(baglantiDizesi, tenant);
        var (_, digerVeritabani) = await TenantEkleAsync(baglantiDizesi);
        await MetadataYazAsync(baglantiDizesi, digerVeritabani, Sunucu, "diger_db", "diger_kullanici");

        var hata = await Assert.ThrowsAsync<TenantVeritabaniMetadataHatasi>(() => OkuAsync(baglantiDizesi, tenant));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.KayitYok, hata.Sinif);
    }

    [Fact]
    public async Task MetadataBossa_MetadataYokSinifiyla_Reddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var (tenant, _) = await TenantEkleAsync(baglantiDizesi);

        var hata = await Assert.ThrowsAsync<TenantVeritabaniMetadataHatasi>(() => OkuAsync(baglantiDizesi, tenant));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.MetadataYok, hata.Sinif);
    }

    [Fact]
    public async Task SunucuIzinListesindeYoksa_IzinliDegilSinifiyla_Reddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var (tenant, veritabani) = await TenantEkleAsync(baglantiDizesi);
        await MetadataYazAsync(baglantiDizesi, veritabani, "PG-TENANT-01.test.invalid", "tenant_db", "tenant_kullanici");

        var hata = await Assert.ThrowsAsync<TenantVeritabaniMetadataHatasi>(() => OkuAsync(baglantiDizesi, tenant));

        Assert.Equal(TenantVeritabaniMetadataHataSinifi.SunucuIzinliDegil, hata.Sinif);
        Assert.DoesNotContain("PG-TENANT-01", hata.ToString(), StringComparison.Ordinal);
    }

    private static async Task<TenantVeritabaniMetadatasi> OkuAsync(string baglantiDizesi, Tenant tenant)
    {
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        return await new TenantVeritabaniMetadataOkuyucu(baglam, IzinListesi)
            .OkuAsync(SentetikTenantBaglamiCozucu.Coz(tenant));
    }

    private static async Task<(Tenant Tenant, Guid VeritabaniId)> TenantEkleAsync(string baglantiDizesi)
    {
        var tenant = Tenant.Olustur();
        var veritabani = TenantVeritabani.Olustur(tenant.Id);
        await KaydetAsync(baglantiDizesi, tenant, veritabani);
        return (tenant, veritabani.Id);
    }

    private static async Task MetadataYazAsync(
        string baglantiDizesi, Guid veritabaniId, string sunucu, string veritabaniAdi, string kullaniciAdi)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            """
            UPDATE master.tenant_veritabani
            SET sunucu = @sunucu, port = 5432, veritabani_adi = @veritabani, kullanici_adi = @kullanici,
                secret_referansi = 'tenants/' || tenant_id::text || '/db'
            WHERE id = @id
            """,
            baglanti);
        komut.Parameters.AddWithValue("sunucu", sunucu);
        komut.Parameters.AddWithValue("veritabani", veritabaniAdi);
        komut.Parameters.AddWithValue("kullanici", kullaniciAdi);
        komut.Parameters.AddWithValue("id", veritabaniId);
        Assert.Equal(1, await komut.ExecuteNonQueryAsync());
    }

    private static async Task KaydetAsync(string baglantiDizesi, params object[] varliklar)
    {
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.AddRange(varliklar);
        await baglam.SaveChangesAsync();
    }

    private async Task<string> GocUygulanmisVeritabaniAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await baglam.Database.MigrateAsync();
        return baglantiDizesi;
    }
}
