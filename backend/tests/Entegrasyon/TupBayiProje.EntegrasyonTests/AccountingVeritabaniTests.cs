using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-100 / SOT-ACC-001 / ADR-016: Accounting'in cari defteri diger modul
// kataloglariyla ayni tenant DB'ye forward-only eklenir; bilesik FK, tekil
// idempotency anahtari ve append-only trigger'lar DB'de kanitlanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class AccountingVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 13, 14, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_CariSurumu_TabloyuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.CariSurumu);

        Assert.True(await TabloVarMiAsync(dize, "cari_hareket"));
        Assert.Equal(12, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_KrediSurumu_SartTablosunuVeVadeKolonunuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KrediSurumu);

        Assert.True(await TabloVarMiAsync(dize, "musteri_kredi_sarti"));
        // vade_tarihi kolonu cari_hareket'e eklendi.
        var kolon = await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.columns " +
            "WHERE table_schema = 'tup' AND table_name = 'cari_hareket' AND column_name = 'vade_tarihi'");
        Assert.Equal("1", kolon);
        Assert.Equal(13, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_KrediVadeSinirSurumu_KisitiVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KrediVadeSinirSurumu);

        // ck_kredi_vade artik 0'i reddeder (domain/contract minimum:1).
        var tanim = await TekDegerSorAsync(
            dize,
            "SELECT pg_get_constraintdef(oid) FROM pg_constraint WHERE conname = 'ck_kredi_vade'");
        Assert.Contains("vade_gunu >= 1", tanim);
        Assert.Equal(15, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_KrediVadeSinirSurumu_EskiSifirVadeleriNullYapar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        // Eski kisit (>=0) altinda vade=0 anlami "pesin"di; yeni modelde pesin
        // NULL — adim veriyi anlam koruyarak normalize eder.
        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KrediSurumu);
        var isletmeId = Guid.CreateVersion7();
        var musteriId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            $"INSERT INTO tup.isletme (id, unvan, olusturma_zamani, guncelleme_zamani) VALUES ('{isletmeId}', 'Isletme', now(), now()); " +
            $"INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) VALUES ('{musteriId}', '{isletmeId}', 'Bireysel', 'Ad', now(), now()); " +
            $"INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, vade_gunu, olusturma_zamani, guncelleme_zamani) VALUES ('{isletmeId}', '{musteriId}', 0, now(), now())");

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KrediVadeSinirSurumu);

        var vade = await TekDegerSorAsync(
            dize,
            $"SELECT coalesce(vade_gunu::text, 'NULL') FROM tup.musteri_kredi_sarti WHERE musteri_id = '{musteriId}'");
        Assert.Equal("NULL", vade);
    }

    [Fact]
    public async Task Baglam_KrediSarti_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        var sart = MusteriKrediSarti.Olustur(musteri.IsletmeId, musteri.Id, 7500.25m, 30, Simdi);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriKrediSartlari.Add(sart);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.MusteriKrediSartlari.AsNoTracking()
            .SingleAsync(k => k.MusteriId == musteri.Id);
        Assert.Equal(7500.25m, okunan.KrediLimiti);
        Assert.Equal(30, okunan.VadeGunu);
    }

    [Fact]
    public async Task Baglam_VadeTarihiHareketeYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        var sart = MusteriKrediSarti.Olustur(musteri.IsletmeId, musteri.Id, null, 30, Simdi);
        var vade = sart.VadeTarihiHesapla(Simdi);
        var kayit = CariHareket.Olustur(
            musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 100m, null, null, "post-1", Simdi, vade);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriKrediSartlari.Add(sart);
            baglam.CariHareketler.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        var okunan = await TekDegerSorAsync(
            dize, $"SELECT vade_tarihi::text FROM tup.cari_hareket WHERE id = '{kayit.Id}'");
        Assert.Equal("2027-01-12", okunan);
    }

    [Fact]
    public async Task Baglam_GecersizKrediSarti_KisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        // ck_kredi_limit: negatif limit; ck_kredi_vade: 3650 ustu vade;
        // pk: ayni musteri icin ikinci sart satiri.
        foreach (var sql in new[]
        {
            "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, kredi_limiti, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{musteri.IsletmeId}', '{musteri.Id}', -1, now(), now())",
            "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, vade_gunu, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{musteri.IsletmeId}', '{musteri.Id}', 3651, now(), now())",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }

        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{musteri.IsletmeId}', '{musteri.Id}', now(), now())");
        var hata2 = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{musteri.IsletmeId}', '{musteri.Id}', now(), now())"));
        Assert.Equal("23505", hata2.SqlState);
    }


    [Fact]
    public async Task Baglam_CariHareket_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        var kayit = CariHareket.Olustur(
            musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 125.50m,
            "TAH-2026-000042", "Satis borcu", "post-1", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.CariHareketler.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.CariHareketler.AsNoTracking().SingleAsync(k => k.Id == kayit.Id);
        Assert.Equal(musteri.Id, okunan.MusteriId);
        Assert.Equal(CariHareketTuru.Borc, okunan.Turu);
        Assert.Equal(125.50m, okunan.Tutar);
        Assert.Equal("post-1", okunan.IdempotencyAnahtari);
    }

    [Fact]
    public async Task Baglam_TersKayit_OrijinalKaydaBagliKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        var orijinal = CariHareket.Olustur(
            musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 100m, null, null, "post-1", Simdi);
        var ters = CariHareket.TersKayitOlustur(orijinal, "ters-1", Simdi.AddMinutes(5));

        // EF iliskisi yok — ters kayit orijinalden sonra ayrı posting olarak yazilir.
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.CariHareketler.Add(orijinal);
            await baglam.SaveChangesAsync();
            baglam.CariHareketler.Add(ters);
            await baglam.SaveChangesAsync();
        }

        // Bakiye = SUM(borc) - SUM(alacak) = 100 - 100 = 0; ledger kanitli.
        var bakiye = await TekDegerSorAsync(
            dize,
            "SELECT coalesce(sum(CASE WHEN turu='Borc' THEN tutar ELSE -tutar END),0)::text " +
            $"FROM tup.cari_hareket WHERE musteri_id = '{musteri.Id}'");
        Assert.Equal("0.0000", bakiye);
    }

    [Fact]
    public async Task Baglam_IkinciTersKayit_UniqueKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        var orijinal = CariHareket.Olustur(
            musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 100m, null, null, "post-1", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.CariHareketler.Add(orijinal);
            await baglam.SaveChangesAsync();
            baglam.CariHareketler.Add(CariHareket.TersKayitOlustur(orijinal, "ters-1", Simdi.AddMinutes(5)));
            await baglam.SaveChangesAsync();
        }

        // INV-FIN-002: ayni kayda farkli anahtarli ikinci reversal reddedilir —
        // tekrar duzeltme bakiyeyi bozar.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, ters_kayit_id, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Alacak', 100, 'ters-2', '{orijinal.Id}', now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_AyniIdempotencyAnahtariylaIkinciPosting_UniqueKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.CariHareketler.Add(CariHareket.Olustur(
                musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 100m, null, null, "post-1", Simdi));
            await baglam.SaveChangesAsync();
        }

        // INV-FIN-004: ayni anahtarli tekrar posting ikinci etki uretmez.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Alacak', 50, 'post-1', now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_BaskaIsletmeninMusterisineHareket_FkKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        // Bilesik FK: (rastgele isletme_id, gercek musteri_id) eslesmez.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{musteri.Id}', 'Borc', 10, 'p-9', now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_GecersizCariAlanlar_CheckKisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        // ck_cari_turu: kapali kume disi; ck_cari_tutar: 0/negatif;
        // ck_cari_id_v7: v7 disi uuid — EF disi yazimlar da zorlanir.
        foreach (var sql in new[]
        {
            $"INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Kredi', 10, 'n-1', now())",
            $"INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 0, 'n-2', now())",
            $"INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Alacak', -5, 'n-3', now())",
            $"INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.NewGuid()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 10, 'n-4', now())",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    [Fact]
    public async Task Baglam_AlacakKaydindaVadeTarihi_CheckKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        // ck_cari_vade_borc: vade yalniz Borc kaydinininidir; tahsilat aging'e
        // vadeyle girmez (domain reddi + DB derinlemesine savunma).
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, vade_tarihi, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Alacak', 10, 'n-5', '2027-01-01', now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_KrediSartiSifirVadeVeBilesikFk_KisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);

        // ck_kredi_vade (sikilastirilmis): 0 gecersiz — pesin NULL'dur.
        var sifir = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, vade_gunu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{musteri.IsletmeId}', '{musteri.Id}', 0, now(), now())"));
        Assert.Equal("23514", sifir.SqlState);

        // fk_kredi_musteri: (rastgele isletme_id, gercek musteri_id) eslesmez.
        var fk = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_kredi_sarti (isletme_id, musteri_id, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{musteri.Id}', now(), now())"));
        Assert.Equal("23503", fk.SqlState);
    }

    [Fact]
    public async Task Baglam_CariLedgerAppendOnly_UpdateDeleteVeTruncateEngellenir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var musteri = await IsletmeVeMusteriKurAsync(dize, tenantBaglami);
        var kayit = CariHareket.Olustur(
            musteri.IsletmeId, musteri.Id, CariHareketTuru.Borc, 100m, null, null, "post-1", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.CariHareketler.Add(kayit);
            await baglam.SaveChangesAsync();
        }

        // INV-FIN-002: tamamlanmis cari kayit degistirilemez/silinemez.
        foreach (var sql in new[]
        {
            $"UPDATE tup.cari_hareket SET tutar = 200 WHERE id = '{kayit.Id}'",
            $"DELETE FROM tup.cari_hareket WHERE id = '{kayit.Id}'",
            "TRUNCATE tup.cari_hareket",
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
            .UygulaAsync(dize, AccountingMigrationAdimlari.KrediVadeSinirSurumu);
        return dize;
    }

    private static async Task<Musteri> IsletmeVeMusteriKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, "Kara Market", null, null, Simdi);
        await using (var baglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Musteriler.Add(musteri);
            await baglam.SaveChangesAsync();
        }

        return musteri;
    }

    private static AccountingTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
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
