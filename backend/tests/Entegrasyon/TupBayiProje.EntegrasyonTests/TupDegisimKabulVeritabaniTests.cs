using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-112 / SOT-CYL-002: cross-brand degisim kabul listesi — Cylinders
// sahip; aktif kabul (isletme, marka) basina tektir, pasif kayit
// markayi serbest birakir. Evaluation contract'i sonraki pakette.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TupDegisimKabulVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_DegisimKabulSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CylindersMigrationAdimlari.DegisimKabulSurumu);

        Assert.True(await TabloVarMiAsync(dize, "tup_degisim_kabul"));
        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 4 + Inventory 3.
        Assert.Equal(20, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_KabulKaydi_YasamDongusuyleKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletmeId = await FiksturKurAsync(dize, tenantBaglami);

        var kabul = TupDegisimKabul.Olustur(isletmeId, "  Ipragaz ", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.TupDegisimKabulleri.Add(kabul);
            await baglam.SaveChangesAsync();
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yuklu = await baglam.TupDegisimKabulleri.SingleAsync();
            yuklu.Pasiflestir(Simdi.AddDays(7));
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var son = await oku.TupDegisimKabulleri.AsNoTracking().SingleAsync();
        Assert.Equal("Ipragaz", son.Marka);
        Assert.False(son.Aktif);
        Assert.Equal(Simdi.AddDays(7).ToUniversalTime(), son.PasiflestirmeZamani);
    }

    [Fact]
    public async Task DbKisitlari_TekAktifKabulVeTutarliligiZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletmeId = await FiksturKurAsync(dize, tenantBaglami);

        await KomutCalistirAsync(dize,
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'Ipragaz', now())");

        // Ayni marka icin ikinci aktif kabul (ux_degisim_kabul_marka).
        await AssertSqlHatasiAsync(dize, "23505",
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'Ipragaz', now())");
        // Harf duyarsiz tekillik: 'IPRAGAZ' de ayni kabul sayilir.
        await AssertSqlHatasiAsync(dize, "23505",
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'IPRAGAZ', now())");
        // Bos marka metni.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', '   ', now())");
        // Pasiflestirme zamani olusturmadan once olamaz.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.tup_degisim_kabul " +
            "(id, isletme_id, marka, olusturma_zamani, pasiflestirme_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'Bizimgaz', now(), now() - interval '1 day')");
        // uuid-v7 disi kimlik.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.NewGuid()}', '{isletmeId}', 'Mogaz', now())");
        // Baska isletmeye ait olmayan kimlige kabul (isletme FK).
        await AssertSqlHatasiAsync(dize, "23503",
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', 'Lipetgaz', now())");
    }

    [Fact]
    public async Task DbKisitlari_PasifKabulSonrasiAyniMarkaYenidenAcilabilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletmeId = await FiksturKurAsync(dize, tenantBaglami);

        await KomutCalistirAsync(dize,
            "INSERT INTO tup.tup_degisim_kabul " +
            "(id, isletme_id, marka, olusturma_zamani, pasiflestirme_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'Ipragaz', now(), now())");
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.tup_degisim_kabul (id, isletme_id, marka, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{isletmeId}', 'Ipragaz', now())");

        Assert.Equal(2, await KayitSayisiAsync(dize, "tup.tup_degisim_kabul"));
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, CylindersMigrationAdimlari.DegisimKabulSurumu);
        return dize;
    }

    private static async Task<Guid> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Isletmeler.Add(isletme);
        await baglam.SaveChangesAsync();
        return isletme.Id;
    }

    private static CylindersTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task AssertSqlHatasiAsync(string dize, string sqlState, string sql)
    {
        var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
        Assert.Equal(sqlState, hata.SqlState);
    }

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        "1" == await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.tables " +
            $"WHERE table_schema = '{SqlTenantMigrationUygulayici.SemaAdi}' AND table_name = '{tablo}'");

    private static async Task<int> KayitSayisiAsync(string dize, string tablo) =>
        int.Parse(
            await TekDegerSorAsync(dize, $"SELECT count(*) FROM {tablo}"),
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (await komut.ExecuteScalarAsync())?.ToString() ?? string.Empty;
    }
}
