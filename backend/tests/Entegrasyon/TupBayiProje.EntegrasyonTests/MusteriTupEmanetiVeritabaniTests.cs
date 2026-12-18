using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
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

// TBP-111 / SOT-CYL-003: musteri-tup emanet kaydi — iliski ve depozito
// sorumlulugu Cylinders'tadir; tek aktif donem kismi unique ile,
// Kapali kayitlarin degismezligi ve silinemezligi trigger ile zorlanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class MusteriTupEmanetiVeritabaniTests(PostgreSqlKonteyneri postgreSql)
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
    public async Task UygulaAsync_MusteriTupEmanetiSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CylindersMigrationAdimlari.MusteriTupEmanetiSurumu);

        Assert.True(await TabloVarMiAsync(dize, "musteri_tup_emaneti"));
        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 3 + Inventory 3.
        Assert.Equal(19, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_Emanet_YasamDongusuyleKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        var emanet = MusteriTupEmaneti.Olustur(
            fikstur.IsletmeId, fikstur.MusteriId, fikstur.TupTuruId, 450.50m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriTupEmanetleri.Add(emanet);
            await baglam.SaveChangesAsync();
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yuklu = await baglam.MusteriTupEmanetleri.SingleAsync();
            yuklu.DepozitoGuncelle(500m);
            yuklu.Kapat(Simdi.AddDays(30));
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var son = await oku.MusteriTupEmanetleri.AsNoTracking().SingleAsync();
        Assert.Equal(500m, son.DepozitoBirimTutari);
        Assert.Equal(EmanetDurumu.Kapali, son.Durum);
        Assert.Equal(Simdi.AddDays(30).ToUniversalTime(), son.KapanisZamani);
    }

    [Fact]
    public async Task DbKisitlari_TekAktifDonemVeTutarliligiZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var eklenis =
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 100, 'Aktif', now())";
        await KomutCalistirAsync(dize, eklenis);

        // Ayni musteri + tup turu icin ikinci aktif donem (ux_emanet_aktif).
        await AssertSqlHatasiAsync(dize, "23505",
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 200, 'Aktif', now())");
        // Kapali durum icin kapanis_zamani zorunlu.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 100, 'Kapali', now())");
        // Negatif depozito ve kapali durum kumesi disi deger.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', -1, 'Aktif', now())");
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 100, 'Bozuk', now())");
        // Baska isletmenin musterisine emanet (bilesik FK).
        await AssertSqlHatasiAsync(dize, "23503",
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 100, 'Aktif', now())");
    }

    [Fact]
    public async Task DbKisitlari_KapaliDonemSonrasiYeniEmanetAcabilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        var ilkId = Guid.CreateVersion7();
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani, kapanis_zamani) VALUES (" +
            $"'{ilkId}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', '{fikstur.TupTuruId}', " +
            "100, 'Kapali', now(), now())");

        // Kapali kayit guncellenemez ve silinemez.
        await AssertSqlHatasiAsync(dize, "P0001",
            $"UPDATE tup.musteri_tup_emaneti SET depozito_birim_tutari = 200 WHERE id = '{ilkId}'");
        await AssertSqlHatasiAsync(dize, "P0001",
            $"DELETE FROM tup.musteri_tup_emaneti WHERE id = '{ilkId}'");

        // Yeni aktif donem ayni musteri + tup turu icin acilabilir.
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.musteri_tup_emaneti (id, isletme_id, musteri_id, tup_turu_id, " +
            "depozito_birim_tutari, durum, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'{fikstur.TupTuruId}', 150, 'Aktif', now())");
        Assert.Equal(2, await KayitSayisiAsync(dize, "tup.musteri_tup_emaneti"));
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, CylindersMigrationAdimlari.MusteriTupEmanetiSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, "Musteri A.S.", null, null, Simdi);
        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);

        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        await using (var baglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Musteriler.Add(musteri);
            await baglam.SaveChangesAsync();
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        return new Fikstur(isletme.Id, musteri.Id, tupTuru.Id);
    }

    private sealed record Fikstur(Guid IsletmeId, Guid MusteriId, Guid TupTuruId);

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

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        var deger = await komut.ExecuteScalarAsync();
        return deger?.ToString() ?? string.Empty;
    }

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
