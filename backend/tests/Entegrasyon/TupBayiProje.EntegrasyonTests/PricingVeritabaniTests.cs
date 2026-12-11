using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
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

// TBP-99 / SOT-PRI-001 / ADR-016: Pricing'in fiyat tablolari diger modul
// kataloglariyla ayni tenant DB'ye forward-only eklenir; bilesik FK'ler
// isletme ici tutarliligi DB'de zorlar.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class PricingVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 13, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_FiyatSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, PricingMigrationAdimlari.FiyatSurumu);

        Assert.True(await TabloVarMiAsync(dize, "urun_fiyat_kaydi"));
        Assert.True(await TabloVarMiAsync(dize, "musteri_ozel_fiyat_kaydi"));
        Assert.Equal(11, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_UrunFiyatKaydi_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);

        var kayit = UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 125.50m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.UrunFiyatKayitlari.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.UrunFiyatKayitlari.AsNoTracking().SingleAsync(k => k.Id == kayit.Id);
        Assert.Equal(urun.Id, okunan.UrunId);
        Assert.Equal(125.50m, okunan.Tutar);
        Assert.Equal(Simdi, okunan.KayitZamani);
    }

    [Fact]
    public async Task Baglam_AktifFiyat_EnSonKayittir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.UrunFiyatKayitlari.Add(UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 100m, Simdi));
            baglam.UrunFiyatKayitlari.Add(
                UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 140m, Simdi.AddMinutes(5)));
            await baglam.SaveChangesAsync();
        }

        // Aktif fiyat gecmisin en son kaydidir; eski kayitlar immutable kalir.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var aktif = await oku.UrunFiyatKayitlari.AsNoTracking()
            .Where(k => k.IsletmeId == isletme.Id && k.UrunId == urun.Id)
            .OrderByDescending(k => k.KayitZamani)
            .FirstAsync();
        Assert.Equal(140m, aktif.Tutar);
        Assert.Equal(2, await oku.UrunFiyatKayitlari.CountAsync());
    }

    [Fact]
    public async Task Baglam_MusteriOzelFiyatKaydi_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        var kayit = MusteriOzelFiyatKaydi.Olustur(isletme.Id, musteri.Id, urun.Id, 99.90m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriOzelFiyatKayitlari.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.MusteriOzelFiyatKayitlari.AsNoTracking().SingleAsync(k => k.Id == kayit.Id);
        Assert.Equal(musteri.Id, okunan.MusteriId);
        Assert.Equal(99.90m, okunan.Tutar);
    }

    [Fact]
    public async Task Baglam_BaskaIsletmeninUrununeFiyat_FkKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (_, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);

        // Bilesik FK: (rastgele isletme_id, gercek urun_id) eslesmez.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.urun_fiyat_kaydi (id, isletme_id, urun_id, tutar, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{urun.Id}', 10, now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_BaskaIsletmeninMusterisineOzelFiyat_FkKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_ozel_fiyat_kaydi " +
                "(id, isletme_id, musteri_id, urun_id, tutar, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', " +
                $"'{musteri.Id}', '{urun.Id}', 10, now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_SifirVeyaNegatifTutar_CheckKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.urun_fiyat_kaydi (id, isletme_id, urun_id, tutar, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{urun.Id}', 0, now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_FiyatGecmisiAppendOnly_UpdateVeDeleteEngellenir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);
        var kayit = UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 100m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.UrunFiyatKayitlari.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        // Duzeltme geriye donuk degil yeni kayitla yapilir; veri katmani zorlar.
        var update = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize, $"UPDATE tup.urun_fiyat_kaydi SET tutar = 200 WHERE id = '{kayit.Id}'"));
        Assert.Equal("P0001", update.SqlState);

        var silme = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize, $"DELETE FROM tup.urun_fiyat_kaydi WHERE id = '{kayit.Id}'"));
        Assert.Equal("P0001", silme.SqlState);

        // TRUNCATE satir trigger'larini atlamaz — statement trigger'i engeller.
        var kes = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(dize, "TRUNCATE tup.urun_fiyat_kaydi"));
        Assert.Equal("P0001", kes.SqlState);
    }

    [Fact]
    public async Task Baglam_OzelFiyatGecersizAlanlar_CheckKisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        // ck_ozel_fiyat_tutar: 0/negatif; ck_ozel_fiyat_id_v7: v7 disi uuid.
        foreach (var sql in new[]
        {
            $"INSERT INTO tup.musteri_ozel_fiyat_kaydi (id, isletme_id, musteri_id, urun_id, tutar, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{musteri.Id}', '{urun.Id}', 0, now())",
            $"INSERT INTO tup.musteri_ozel_fiyat_kaydi (id, isletme_id, musteri_id, urun_id, tutar, kayit_zamani) " +
            $"VALUES ('{Guid.NewGuid()}', '{isletme.Id}', '{musteri.Id}', '{urun.Id}', 10, now())",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    [Fact]
    public async Task Baglam_OzelFiyatAppendOnly_UpdateDeleteVeTruncateEngellenir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, urun) = await IsletmeVeUrunKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);
        var kayit = MusteriOzelFiyatKaydi.Olustur(isletme.Id, musteri.Id, urun.Id, 99.90m, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriOzelFiyatKayitlari.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        // Ozel fiyat defteri de append-only: duzeltme yeni kayitla yapilir.
        foreach (var sql in new[]
        {
            $"UPDATE tup.musteri_ozel_fiyat_kaydi SET tutar = 50 WHERE id = '{kayit.Id}'",
            $"DELETE FROM tup.musteri_ozel_fiyat_kaydi WHERE id = '{kayit.Id}'",
            "TRUNCATE tup.musteri_ozel_fiyat_kaydi",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("P0001", hata.SqlState);
        }
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, CustomersMigrationAdimlari.MusteriVersiyonSurumu);
        return dize;
    }

    private static async Task<(Isletme, Urun)> IsletmeVeUrunKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var urun = Urun.Olustur(isletme.Id, "12kg Ticari Tup", UrunTuru.Tup, Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Isletmeler.Add(isletme);
        baglam.Urunler.Add(urun);
        await baglam.SaveChangesAsync();
        return (isletme, urun);
    }

    private static async Task<Musteri> MusteriKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
        Isletme isletme)
    {
        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, "Kara Market", null, null, Simdi);
        await using var baglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Musteriler.Add(musteri);
        await baglam.SaveChangesAsync();
        return musteri;
    }

    private static PricingTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<PricingTenantVeritabaniBaglami>()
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
