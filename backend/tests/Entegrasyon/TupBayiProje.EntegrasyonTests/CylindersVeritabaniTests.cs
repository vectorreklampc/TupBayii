using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-107 / SOT-CYL-001 / ADR-016: Cylinders'in tup.tup_turu tablosu diger
// modul kataloglariyla ayni tenant DB'ye forward-only eklenir; EF baglami
// kendi DogrulanmisTenantBaglami'siyle kurulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class CylindersVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_TupTuruSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CylindersMigrationAdimlari.TupTuruSurumu);

        Assert.True(await TabloVarMiAsync(dize, "tup_turu"));
        Assert.Equal(8, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_TupTuru_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.TupTurleri.AsNoTracking().SingleAsync(tur => tur.Id == tupTuru.Id);
        Assert.Equal("12 kg Ev Tupu", okunan.Ad);
        Assert.Equal("Aygaz", okunan.Marka);
        Assert.Equal(12m, okunan.KapasiteKg);
        Assert.Null(okunan.PasiflestirmeZamani);
    }

    [Fact]
    public async Task Kisit_AyniIsletmedeTekrarliAd_ReddedilirPasifSerbestBirakir()
    {
        // ux_tup_turu_isletme_ad: iki aktif tup turu ayni isletmede ayni adi
        // tasiyamaz; pasiflestirilen kayit adi serbest birakir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        tupTuru.Pasiflestir(Simdi.AddMinutes(1));
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        // Pasif kayit adi tutarken ayni adli aktif kayda izin verir.
        var yeni = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.TupTurleri.Add(yeni);
            await baglam.SaveChangesAsync();
        }

        // Ikinci aktif ayni ad reddedilir (23505).
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.tup_turu (id, isletme_id, ad, marka, kapasite_kg, " +
                "olusturma_zamani, guncelleme_zamani) VALUES " +
                $"('{Guid.CreateVersion7()}', '{isletme.Id}', '12 kg Ev Tupu', 'BP', 12, " +
                "now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Kisit_OlmayanIsletmeyeTupTuru_Reddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.tup_turu (id, isletme_id, ad, marka, kapasite_kg, " +
                "olusturma_zamani, guncelleme_zamani) VALUES " +
                $"('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', 'Tup', 'Aygaz', 12, " +
                "now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Kisit_SifirVeyaNegatifKapasiteVeBoslukluAd_Reddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        foreach (var sql in new[]
        {
            // ck_tup_turu_kapasite: kapasite > 0 zorunludur.
            "INSERT INTO tup.tup_turu (id, isletme_id, ad, marka, kapasite_kg, " +
            "olusturma_zamani, guncelleme_zamani) VALUES " +
            $"('{Guid.CreateVersion7()}', '{isletme.Id}', 'Tup', 'Aygaz', 0, now(), now())",
            // ck_tup_turu_ad: yalniz bosluk karakterlerinden olusan ad.
            "INSERT INTO tup.tup_turu (id, isletme_id, ad, marka, kapasite_kg, " +
            "olusturma_zamani, guncelleme_zamani) VALUES " +
            $"('{Guid.CreateVersion7()}', '{isletme.Id}', E' \t\n ', 'Aygaz', 12, now(), now())",
            // ck_tup_turu_pasif: pasif zamani olusturma'dan once olamaz.
            "INSERT INTO tup.tup_turu (id, isletme_id, ad, marka, kapasite_kg, " +
            "olusturma_zamani, guncelleme_zamani, pasiflestirme_zamani) VALUES " +
            $"('{Guid.CreateVersion7()}', '{isletme.Id}', 'Tup2', 'Aygaz', 12, " +
            "now(), now(), now() - interval '1 hour')",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, CylindersMigrationAdimlari.TupTuruSurumu);
        return dize;
    }

    private static async Task<Isletme> IsletmeKurAsync(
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
        return isletme;
    }

    private static CylindersTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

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
