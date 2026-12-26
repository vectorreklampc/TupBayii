using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-108 / SOT-INV-001 / INV-STK-003: tup.stok_lokasyon kapali lokasyon
// kumesini ve bilesik FK'lerini kurar; EF baglami kendi
// DogrulanmisTenantBaglami'siyle calisir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class InventoryVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_StokLokasyonSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokLokasyonSurumu);

        Assert.True(await TabloVarMiAsync(dize, "stok_lokasyon"));
        // Katalogda hedefe kadar (ordinal) tum modul adimlari uygulanir.
        var beklenen = TumAdimlar.Count(
            adim => string.CompareOrdinal(
                adim.SurumId, InventoryMigrationAdimlari.StokLokasyonSurumu) <= 0);
        Assert.Equal(beklenen, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_KapaliLokasyonKumesiyleKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var depo = await DepoKurAsync(dize, tenantBaglami, isletme.Id);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);
        var aracId = Guid.CreateVersion7();

        var depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
        var aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Simdi);
        var musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.AddRange(depoLokasyon, aracLokasyon, musteriLokasyon);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunanDepo = await oku.StokLokasyonlar.AsNoTracking()
            .SingleAsync(lokasyon => lokasyon.Id == depoLokasyon.Id);
        Assert.Equal(LokasyonTuru.Depo, okunanDepo.Turu);
        Assert.Equal(depo.Id, okunanDepo.DepoId);
        var okunanArac = await oku.StokLokasyonlar.AsNoTracking()
            .SingleAsync(lokasyon => lokasyon.Id == aracLokasyon.Id);
        Assert.Equal(LokasyonTuru.Arac, okunanArac.Turu);
        Assert.Equal(aracId, okunanArac.AracId);
        var okunanMusteri = await oku.StokLokasyonlar.AsNoTracking()
            .SingleAsync(lokasyon => lokasyon.Id == musteriLokasyon.Id);
        Assert.Equal(LokasyonTuru.Musteri, okunanMusteri.Turu);
        Assert.Equal(musteri.Id, okunanMusteri.MusteriId);
    }

    [Fact]
    public async Task Kisit_TuruyleUyusmayanHedef_Reddedilir()
    {
        // ck_lokasyon_tek_hedef: turu ile dolu hedef kolonu birebir uyumlu
        // olmak zorundadir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var depo = await DepoKurAsync(dize, tenantBaglami, isletme.Id);

        foreach (var sql in new[]
        {
            // Depo turunde depo_id zorunludur.
            LokasyonInsert(isletme.Id, "'Depo'", "NULL", "NULL", "NULL"),
            // Depo turunde arac_id tasiyamaz.
            LokasyonInsert(isletme.Id, "'Depo'", $"'{depo.Id}'", $"'{Guid.CreateVersion7()}'", "NULL"),
            // Arac turunde depo_id tasiyamaz.
            LokasyonInsert(isletme.Id, "'Arac'", $"'{depo.Id}'", $"'{Guid.CreateVersion7()}'", "NULL"),
            // Kapali kume disi tur reddedilir (ck_lokasyon_turu).
            LokasyonInsert(isletme.Id, "'Santiye'", "NULL", "NULL", "NULL"),
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    [Fact]
    public async Task Kisit_BaskaIsletmeninDepoVeMusterisi_Reddedilir()
    {
        // Bilesik FK'ler: lokasyon ancak ayni isletmeye ait depo/musteri'ye
        // baglanabilir (ux_depo_isletme_id / ux_musteri_isletme_id).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var depo = await DepoKurAsync(dize, tenantBaglami, isletme.Id);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);

        // (rastgele isletme_id, gercek hedef_id) eslesmez.
        foreach (var sql in new[]
        {
            LokasyonInsert(Guid.CreateVersion7(), "'Depo'", $"'{depo.Id}'", "NULL", "NULL"),
            LokasyonInsert(Guid.CreateVersion7(), "'Musteri'", "NULL", "NULL", $"'{musteri.Id}'"),
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23503", hata.SqlState);
        }
    }

    [Fact]
    public async Task Kisit_AyniHedefIcinIkinciAktifLokasyon_ReddedilirPasifSerbestBirakir()
    {
        // ux_lokasyon_*_aktif: her fiziksel hedefin tek aktif lokasyon
        // kaydi olur; pasiflestirme hedefi serbest birakir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var depo = await DepoKurAsync(dize, tenantBaglami, isletme.Id);
        var aracId = Guid.CreateVersion7();
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);

        var ilkDepo = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
        var ilkArac = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Simdi);
        var ilkMusteri = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.AddRange(ilkDepo, ilkArac, ilkMusteri);
            await baglam.SaveChangesAsync();
        }

        // Ikinci aktif lokasyon ayni hedefe yazilamaz (23505).
        foreach (var sql in new[]
        {
            LokasyonInsert(isletme.Id, "'Depo'", $"'{depo.Id}'", "NULL", "NULL"),
            LokasyonInsert(isletme.Id, "'Arac'", "NULL", $"'{aracId}'", "NULL"),
            LokasyonInsert(isletme.Id, "'Musteri'", "NULL", "NULL", $"'{musteri.Id}'"),
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23505", hata.SqlState);
        }

        // Pasiflestirilen hedefe yeni aktif lokasyon kurulabilir.
        ilkDepo.Pasiflestir(Simdi.AddMinutes(5));
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.Update(ilkDepo);
            baglam.StokLokasyonlar.Add(StokLokasyon.DepoIcinOlustur(
                isletme.Id, depo.Id, Simdi.AddMinutes(6)));
            await baglam.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Kisit_PasifZamaniGecmistenOnce_Reddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.stok_lokasyon (id, isletme_id, turu, arac_id, " +
                "olusturma_zamani, guncelleme_zamani, pasiflestirme_zamani) VALUES " +
                $"('{Guid.CreateVersion7()}', '{isletme.Id}', 'Arac', '{Guid.CreateVersion7()}', " +
                "now(), now(), now() - interval '1 hour')"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task MusteriLokasyonBackfill_AktifLokasyonsuzMusteriyeTekKayit_Idempotent()
    {
        // TBP-96 duzeltme kabul 4: onceki surumde aktif olup aktif lokasyonu
        // olmayan her musteriye lokasyon acilir; pasif musterilere ve mevcut
        // lokasyonlara dokunulmaz; ikinci kosu no-op.
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokUyumSurumu);

        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var lokasyonsuz = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);
        var lokasyonlu = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);
        var pasif = Musteri.Olustur(
            isletme.Id, MusteriTuru.Bireysel, "Pasif Musteri", null, null, Simdi);
        pasif.Pasiflestir(Simdi.AddMinutes(10));
        await using (var musteriBaglami = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami))
        {
            musteriBaglami.Musteriler.Add(pasif);
            await musteriBaglami.SaveChangesAsync();
        }

        var mevcutLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, lokasyonlu.Id, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.Add(mevcutLokasyon);
            await baglam.SaveChangesAsync();
        }

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.MusteriLokasyonBackfillSurumu);

        Assert.Equal(
            1,
            await KayitSayisiAsync(
                dize,
                $"tup.stok_lokasyon WHERE musteri_id = '{lokasyonsuz.Id}' " +
                "AND pasiflestirme_zamani IS NULL"));
        // Lokasyonlu musteriye ikinci kayit eklenmez; pasife hic yazilmaz.
        Assert.Equal(
            1,
            await KayitSayisiAsync(
                dize, $"tup.stok_lokasyon WHERE musteri_id = '{lokasyonlu.Id}'"));
        Assert.Equal(
            0,
            await KayitSayisiAsync(
                dize, $"tup.stok_lokasyon WHERE musteri_id = '{pasif.Id}'"));
        Assert.Equal(
            2,
            await KayitSayisiAsync(dize, "tup.stok_lokasyon"));

        // Ikinci kosu kayit sayisini degistirmez.
        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.MusteriLokasyonBackfillSurumu);
        Assert.Equal(
            2,
            await KayitSayisiAsync(dize, "tup.stok_lokasyon"));
    }

    [Fact]
    public async Task MusteriLokasyonuAcAsync_CagiranTransactioninaKatilir_IkinciAktifReddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);
        var uyarlayici = new StokLokasyonYazmaUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();

        // Rollback edilen cagiran transaction'i lokasyonu da goturur.
        await using (var islem = await baglanti.BeginTransactionAsync())
        {
            await uyarlayici.MusteriLokasyonuAcAsync(
                baglanti, islem, isletme.Id, musteri.Id, Simdi);
            await islem.RollbackAsync();
        }
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.stok_lokasyon"));

        await using (var islem = await baglanti.BeginTransactionAsync())
        {
            var lokasyonId = await uyarlayici.MusteriLokasyonuAcAsync(
                baglanti, islem, isletme.Id, musteri.Id, Simdi);
            await islem.CommitAsync();
            Assert.Equal(
                1,
                await KayitSayisiAsync(
                    dize, $"tup.stok_lokasyon WHERE id = '{lokasyonId}'"));
        }

        // Ayni musterinin ikinci aktif lokasyonu unique ihlaliyle cagirana
        // duser (check-then-act yok; ux_lokasyon_musteri_aktif).
        await using (var islem = await baglanti.BeginTransactionAsync())
        {
            await Assert.ThrowsAnyAsync<DbUpdateException>(
                () => uyarlayici.MusteriLokasyonuAcAsync(
                    baglanti, islem, isletme.Id, musteri.Id, Simdi));
        }
    }

    [Fact]
    public async Task MusteriLokasyonuAcAsync_HataCagiranKaydiniDaRollbackEder()
    {
        // TBP-96 duzeltme kabul 2'nin servis tarafi: lokasyon yazimi
        // basarisiz olursa ayni transaction'daki musteri kaydi da kalmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var lokasyonlu = await MusteriKurAsync(dize, tenantBaglami, isletme.Id);
        var uyarlayici = new StokLokasyonYazmaUyarlayici(tenantBaglami);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.Add(
                StokLokasyon.MusteriIcinOlustur(isletme.Id, lokasyonlu.Id, Simdi));
            await baglam.SaveChangesAsync();
        }

        var yeniMusteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Ticari, "Yeni Musteri", null, null, Simdi);
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        await using (var musteriBaglami = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(baglanti).Options,
            tenantBaglami))
        {
            await musteriBaglami.Database.UseTransactionAsync(islem);
            musteriBaglami.Musteriler.Add(yeniMusteri);
            await musteriBaglami.SaveChangesAsync();
        }

        // Lokasyonsuz musteri icin degil, zaten lokasyonu olan musteri icin
        // cagri yapilirken unique ihlali islemi abort eder.
        await Assert.ThrowsAnyAsync<DbUpdateException>(
            () => uyarlayici.MusteriLokasyonuAcAsync(
                baglanti, islem, isletme.Id, lokasyonlu.Id, Simdi));
        await islem.RollbackAsync();

        Assert.Equal(
            0,
            await KayitSayisiAsync(
                dize, $"tup.musteri WHERE id = '{yeniMusteri.Id}'"));
    }

    private static string LokasyonInsert(
        Guid isletmeId, string turu, string depoId, string aracId, string musteriId) =>
        "INSERT INTO tup.stok_lokasyon (id, isletme_id, turu, depo_id, arac_id, musteri_id, " +
        "olusturma_zamani, guncelleme_zamani) VALUES " +
        $"('{Guid.CreateVersion7()}', '{isletmeId}', {turu}, {depoId}, {aracId}, {musteriId}, " +
        "now(), now())";

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokLokasyonSurumu);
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

    private static async Task<Depo> DepoKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Guid isletmeId)
    {
        var depo = Depo.Olustur(isletmeId, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Depolar.Add(depo);
        await baglam.SaveChangesAsync();
        return depo;
    }

    private static async Task<Musteri> MusteriKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Guid isletmeId)
    {
        var musteri = Musteri.Olustur(
            isletmeId, MusteriTuru.Ticari, "Musteri A.S.", null, null, Simdi);
        await using var baglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Musteriler.Add(musteri);
        await baglam.SaveChangesAsync();
        return musteri;
    }

    private static InventoryTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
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
