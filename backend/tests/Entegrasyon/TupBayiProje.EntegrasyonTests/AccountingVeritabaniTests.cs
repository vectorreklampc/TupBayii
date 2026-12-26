using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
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

    // ---- TBP-143 / SOT-ACC-002 §2.1-2.2: kasa, vardiya, kasa_hareket ----

    [Fact]
    public async Task UygulaAsync_KasaSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KasaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "kasa"));
        Assert.True(await TabloVarMiAsync(dize, "vardiya"));
        Assert.True(await TabloVarMiAsync(dize, "kasa_hareket"));
        Assert.Equal(17, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task KasaTanimlaAsync_SubeVeAdlaKaliciOlur_AyniAdReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));

        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        Assert.Equal(KasaDurumu.Aktif, kasa.Durum);

        // ux_kasa_sube_ad: subede ayni adli ikinci aktif kasa kararli ret.
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi));
        Assert.Contains("KASA_AD_TEKRAR", hata.Message);
    }

    [Fact]
    public async Task KasaAcisAsync_VardiyaVeAcilisDevirHareketi_AyniCommitteYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var kullaniciId = Guid.CreateVersion7();

        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 250m, kullaniciId, "acis-1", Simdi);

        Assert.Equal(VardiyaDurumu.Acik, vardiya.Durum);
        Assert.Equal(250m, vardiya.AcilisDevirTutari);

        // Sozlesme §2.1: AcilisDevir ilk defter satiri — ayni commit'te.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var hareket = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.VardiyaId == vardiya.Id);
        Assert.Equal(KasaHareketTuru.AcilisDevir, hareket.Turu);
        Assert.Equal(KasaHareketYonu.Giris, hareket.Yon);
        Assert.Equal(250m, hareket.Tutar);
        Assert.Equal($"kasa-acis:{vardiya.Id}", hareket.IdempotencyAnahtari);
        Assert.Equal(KasaHareket.IsGunuTuret(Simdi), hareket.IsGunu);
    }

    [Fact]
    public async Task KasaAcisAsync_SifirDevir_HareketSatiriUretmez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);

        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);

        Assert.Equal(0m, vardiya.AcilisDevirTutari);
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task KasaAcisAsync_IntentKeyReplayVeConflict()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var kullaniciId = Guid.CreateVersion7();

        var ilk = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, kullaniciId, "acis-1", Simdi);
        var replay = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, kullaniciId, "acis-1", Simdi.AddMinutes(1));

        Assert.Equal(ilk.Id, replay.Id);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.vardiya"));
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.kasa_hareket"));

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaAcisAsync(
                isletme.Id, kasa.Id, 999m, kullaniciId, "acis-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", hata.Message);

        // Acan kullanici da icerigin parcasi — farkli kullaniciyla ayni
        // anahtar replay degil conflict'tir.
        var kullaniciHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaAcisAsync(
                isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", kullaniciHata.Message);
    }

    [Fact]
    public async Task KasaAcisAsync_IkinciAcikVardiya_VardiyaAcikReddi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);

        await servis.KasaAcisAsync(isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);

        // ux_vardiya_kasa_acik partial unique — farkli intent-key'li ikinci
        // acilis claim yarisi kaybeder.
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaAcisAsync(
                isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-2", Simdi));
        Assert.Contains("VARDIYA_ACIK", hata.Message);
    }

    [Fact]
    public async Task KasaAcisAsync_EszamanliAyniAnahtar_KazananinVardiyasiReplayEdilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var kurucu = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await kurucu.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var kullaniciId = Guid.CreateVersion7();

        // §4 yarisi: iki baglam ayni intent-key ile acar; ux_vardiya_idempotency
        // kaybedeni kazananin commitli kaydini replay eder.
        var servis1 = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var servis2 = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var sonuclar = await Task.WhenAll(
            servis1.KasaAcisAsync(isletme.Id, kasa.Id, 100m, kullaniciId, "acis-1", Simdi),
            servis2.KasaAcisAsync(isletme.Id, kasa.Id, 100m, kullaniciId, "acis-1", Simdi));

        Assert.Equal(sonuclar[0].Id, sonuclar[1].Id);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.vardiya"));
    }

    [Fact]
    public async Task KasaAcisAsync_EszamanliFarkliIcerik_TekKazananDigeriConflict()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var kurucu = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await kurucu.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var kullaniciId = Guid.CreateVersion7();
        var servis1 = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var servis2 = new KasaServisi(BaglamOlustur(dize, tenantBaglami));

        var sonuclar = await Task.WhenAll(
            servis1.KasaAcisAsync(isletme.Id, kasa.Id, 100m, kullaniciId, "acis-1", Simdi)
                .ContinueWith(t => (Ok: t.Status == TaskStatus.RanToCompletion, Hata: t.Exception?.InnerException)),
            servis2.KasaAcisAsync(isletme.Id, kasa.Id, 500m, kullaniciId, "acis-1", Simdi)
                .ContinueWith(t => (Ok: t.Status == TaskStatus.RanToCompletion, Hata: t.Exception?.InnerException)));

        Assert.Equal(1, sonuclar.Count(s => s.Ok));
        var kaybeden = sonuclar.Single(s => !s.Ok);
        Assert.IsType<InvalidOperationException>(kaybeden.Hata);
        Assert.Contains("IDEMPOTENCY_CONFLICT", kaybeden.Hata!.Message);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.vardiya"));
    }

    [Fact]
    public async Task KasaAcisAsync_PasifVeyaYokKasa_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);

        var yokHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaAcisAsync(
                isletme.Id, Guid.CreateVersion7(), 0m, Guid.CreateVersion7(), "a-1", Simdi));
        Assert.Contains("KASA_YOK", yokHata.Message);

        var pasif = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Yedek Kasa", Simdi);
        await KomutCalistirAsync(dize, $"UPDATE tup.kasa SET durum = 'Pasif' WHERE id = '{pasif.Id}'");

        var pasifHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KasaAcisAsync(
                isletme.Id, pasif.Id, 0m, Guid.CreateVersion7(), "a-2", Simdi));
        Assert.Contains("KASA_DURUM", pasifHata.Message);
    }

    [Fact]
    public async Task VardiyaKapatAsync_LedgerdenBeklenenTutarSnapshotlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 500m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        // +500 devir, +300 musteri tahsilat, -50 gider, +999 sayim farki
        // (beklenen turetimine girmez — §2.2).
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 300m, "Nakit", "TAH-1",
                "t-1", Simdi);
            await sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 50m, null, "kira", "g-1", Simdi);
            await sozlesme.SayimFarkiYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, true, 999m, "sf-1", Simdi);
            await islem.CommitAsync();
        }

        var kapanis = Simdi.AddHours(8);
        var kapanan = await servis.VardiyaKapatAsync(
            isletme.Id, vardiya.Id, Guid.CreateVersion7(), kapanis);

        Assert.Equal(VardiyaDurumu.Kapali, kapanan.Durum);
        Assert.Equal(750m, kapanan.KapanisBeklenenTutari);
        Assert.Equal(kapanis, kapanan.KapanisZamani);

        // Replay: Kapali kayit durum bariyeri olarak dondurulur.
        var replay = await servis.VardiyaKapatAsync(
            isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi.AddHours(9));
        Assert.Equal(vardiya.Id, replay.Id);
        Assert.Equal(750m, replay.KapanisBeklenenTutari);
        Assert.Equal(kapanis, replay.KapanisZamani);
    }

    [Fact]
    public async Task VardiyaKapatAsync_OlmayanVardiya_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.VardiyaKapatAsync(
                isletme.Id, Guid.CreateVersion7(), Guid.CreateVersion7(), Simdi));
        Assert.Contains("VARDIYA_YOK", hata.Message);
    }

    [Fact]
    public async Task HareketYazAsync_KapaliVardiyaVeYanlisVardiya_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await servis.VardiyaKapatAsync(isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();

        await using (var islem1 = await baglanti.BeginTransactionAsync())
        {
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.MusteriTahsilatYazAsync(
                    baglanti, islem1, isletme.Id, kasa.Id, vardiya.Id, 10m, "Nakit", null,
                    "t-1", Simdi));
            Assert.Contains("VARDIYA_DURUM", hata.Message);
            await islem1.RollbackAsync();
        }

        await using (var islem2 = await baglanti.BeginTransactionAsync())
        {
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.MusteriTahsilatYazAsync(
                    baglanti, islem2, isletme.Id, kasa.Id, Guid.CreateVersion7(), 10m, "Nakit",
                    null, "t-2", Simdi));
            Assert.Contains("VARDIYA_YOK", hata.Message);
            await islem2.RollbackAsync();
        }
    }

    [Fact]
    public async Task HareketYazAsync_NullVardiyaIstisnasi_YalnizSatisTahsilat()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        // §2.1: vardiyasiz yazim istisnasi yalniz SatisTahsilat — vardiya
        // acilmamis kasada bile yazilabilir (satis bloklanmaz).
        var satisId = await sozlesme.SatisTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, null, 120m, "Nakit", null, "s-1", Simdi);
        Assert.NotEqual(Guid.Empty, satisId);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.SayimFarkiYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, null, true, 10m, "sf-1", Simdi));
        Assert.Contains("VARDIYA_YOK", hata.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task TersKayitYazAsync_TersYonTekTersVeReplay()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var orijinalId = await sozlesme.MusteriTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 200m, "Nakit", "TAH-1", "t-1",
            Simdi);

        var tersId = await sozlesme.TersKayitYazAsync(
            baglanti, islem, isletme.Id, orijinalId, "ters-1", Simdi.AddMinutes(10));

        // Ayni intent anahtariyla replay — sahiplenen ters doner.
        var replayId = await sozlesme.TersKayitYazAsync(
            baglanti, islem, isletme.Id, orijinalId, "ters-1", Simdi.AddMinutes(11));
        Assert.Equal(tersId, replayId);

        // ux_kasahareket_ters_tek: farkli anahtarli ikinci ters kaybeder ve
        // mevcut tersi replay eder (yarismaci davranis).
        var ikinciId = await sozlesme.TersKayitYazAsync(
            baglanti, islem, isletme.Id, orijinalId, "ters-2", Simdi.AddMinutes(12));
        Assert.Equal(tersId, ikinciId);

        // Tersin tersi reddedilir — yeni islem kaydi tekabulu (§2.7).
        var tersinTersi = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TersKayitYazAsync(
                baglanti, islem, isletme.Id, tersId, "ters-3", Simdi.AddMinutes(13)));
        Assert.Contains("TERS_KAYIT", tersinTersi.Message);

        await islem.CommitAsync();

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var ters = await oku.KasaHareketler.AsNoTracking().SingleAsync(h => h.Id == tersId);
        Assert.Equal(KasaHareketTuru.TersKayit, ters.Turu);
        Assert.Equal(KasaHareketYonu.Cikis, ters.Yon);
        Assert.Equal(orijinalId, ters.TersKayitId);
        Assert.Equal(2, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task TersKayitYazAsync_EszamanliIkiTers_KazananinTersiReplayEdilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        Guid orijinalId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            orijinalId = await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 200m, "Nakit", null, "t-1",
                Simdi);
            await islem.CommitAsync();
        }

        // §4 yarisi: iki farkli anahtarli ters ayni anda; FOR UPDATE
        // kaybedeni bekletir, kazanin tersi replay edilir.
        using var kilitAlindi = new SemaphoreSlim(0);
        await using var k1 = new NpgsqlConnection(dize);
        await using var k2 = new NpgsqlConnection(dize);
        await k1.OpenAsync();
        await k2.OpenAsync();

        var gorev1 = Task.Run(async () =>
        {
            await using var islem = await k1.BeginTransactionAsync();
            var id = await sozlesme.TersKayitYazAsync(
                k1, islem, isletme.Id, orijinalId, "ters-a", Simdi);
            kilitAlindi.Release();
            await Task.Delay(1500);
            await islem.CommitAsync();
            return id;
        });

        await kilitAlindi.WaitAsync();
        var gorev2 = Task.Run(async () =>
        {
            await using var islem = await k2.BeginTransactionAsync();
            var id = await sozlesme.TersKayitYazAsync(
                k2, islem, isletme.Id, orijinalId, "ters-b", Simdi);
            await islem.CommitAsync();
            return id;
        });

        var sonuclar = await Task.WhenAll(gorev1, gorev2);
        Assert.Equal(sonuclar[0], sonuclar[1]);
        Assert.Equal(2, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task TersKayitYazAsync_KapaliVardiyayaTers_VardiyaDurumReddi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        Guid orijinalId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            orijinalId = await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 200m, "Nakit", null, "t-1",
                Simdi);
            await islem.CommitAsync();
        }

        await servis.VardiyaKapatAsync(isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi);

        // Kapanis sonrasi ters: kapali vardiyaya hareket yazilmaz — duzeltme
        // gun sonu duzeltme akisina aittir (sozlesme §3 kopruleri).
        await using var baglanti2 = new NpgsqlConnection(dize);
        await baglanti2.OpenAsync();
        await using var islem2 = await baglanti2.BeginTransactionAsync();
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TersKayitYazAsync(
                baglanti2, islem2, isletme.Id, orijinalId, "ters-1", Simdi));
        Assert.Contains("VARDIYA_DURUM", hata.Message);
        await islem2.RollbackAsync();
    }

    [Fact]
    public async Task TersKayitYazAsync_TuretilmisTurler_Terslenemez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 500m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        Guid devirId;
        await using (var oku = BaglamOlustur(dize, tenantBaglami))
        {
            devirId = (await oku.KasaHareketler.AsNoTracking()
                .SingleAsync(h => h.Turu == KasaHareketTuru.AcilisDevir)).Id;
        }

        Guid sayimFarkiId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            sayimFarkiId = await sozlesme.SayimFarkiYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, true, 10m, "sf-1", Simdi);

            // AcilisDevir vardiya acilis kaydinin parcasi — tersi acilis
            // devir tutariyla tutarsiz kalir.
            var devirHata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.TersKayitYazAsync(
                    baglanti, islem, isletme.Id, devirId, "ters-1", Simdi));
            Assert.Contains("TERS_KAYIT", devirHata.Message);

            // SayimFarki'nin tersi TersKayit olur — beklenen tutara girer ve
            // cift sayim uretir.
            var sayimHata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.TersKayitYazAsync(
                    baglanti, islem, isletme.Id, sayimFarkiId, "ters-2", Simdi));
            Assert.Contains("TERS_KAYIT", sayimHata.Message);
            await islem.CommitAsync();
        }
    }

    [Fact]
    public async Task VardiyaKapatAsync_NegatifBeklenen_SnapshotVeKapanisOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        // Cikislar girisi asar — beklenen negatif snapshot legaldir.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 75m, null, "kira", "g-1", Simdi);
            await islem.CommitAsync();
        }

        var kapanan = await servis.VardiyaKapatAsync(
            isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi.AddHours(8));
        Assert.Equal(VardiyaDurumu.Kapali, kapanan.Durum);
        Assert.Equal(-75m, kapanan.KapanisBeklenenTutari);
    }

    [Fact]
    public async Task VardiyaKapatAsync_KartVeBanka_BeklenenFizikselKasayaGirmez()
    {
        // Sozlesme §2.6 kabul senaryosu (insan bulgusu, kasa kurali
        // duzeltmesi): 100 acilis + 30 nakit - 20 nakit gider = 110
        // beklenen; 70 kart + 50 banka ayri raporlanir, cekmeceye girmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 30m, "Nakit", null, "t-n",
                Simdi);
            await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 70m, "Kart", null, "t-k",
                Simdi);
            await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 50m, "Banka", null, "t-b",
                Simdi);
            await sozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 40m, "Kart", "SAT-1", "s-1",
                Simdi);
            await sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 20m, null, "yakit", "g-1",
                Simdi);
            await islem.CommitAsync();
        }

        var kapanan = await servis.VardiyaKapatAsync(
            isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi.AddHours(8));

        // Beklenen = 100 + 30 - 20 = 110; kart (70+40) ve banka (50)
        // satirlari beklenen'i sisirmez; acilis devri cift sayilmaz.
        Assert.Equal(110m, kapanan.KapanisBeklenenTutari);

        // Yontem kirilimi defterden ayrilabilir — sayim 110 ise fark 0.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satirlar = await oku.KasaHareketler.AsNoTracking()
            .Where(h => h.VardiyaId == vardiya.Id).ToListAsync();
        Assert.Equal(
            110m,
            satirlar.Where(h => h.OdemeTuru == "Kart").Sum(h => h.Tutar));
        Assert.Equal(
            50m,
            satirlar.Where(h => h.OdemeTuru == "Banka").Sum(h => h.Tutar));
        Assert.All(
            satirlar.Where(h => h.Turu is KasaHareketTuru.AcilisDevir
                or KasaHareketTuru.GiderOdemesi),
            h => Assert.Null(h.OdemeTuru));
    }

    [Fact]
    public async Task TersKayitYazAsync_KartTahsilatininTersi_KartKalirVeBeklenenDisi()
    {
        // §2.2: ters satir orijinalin odeme_turu'sunu kopyalar — kart
        // tahsilatin iptali kart kirilimini geri alir, cekmeceye dokunmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();
        var orijinalId = await sozlesme.MusteriTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 70m, "Kart", null, "t-1", Simdi);
        var tersId = await sozlesme.TersKayitYazAsync(
            baglanti, islem, isletme.Id, orijinalId, "ters-1", Simdi.AddMinutes(5));
        await islem.CommitAsync();

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var ters = await oku.KasaHareketler.AsNoTracking().SingleAsync(h => h.Id == tersId);
        Assert.Equal("Kart", ters.OdemeTuru);
        Assert.False(ters.NakitEtkili);
    }

    [Fact]
    public async Task HareketYazAsync_IdempotencyReplayVeConflict()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var id = await sozlesme.GiderOdemeYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 75m, null, "kira", "g-1", Simdi);
        var replay = await sozlesme.GiderOdemeYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 75m, null, "kira", "g-1", Simdi);
        Assert.Equal(id, replay);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 999m, null, "kira", "g-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", hata.Message);

        // Ayni anahtar farkli opsiyonel icerikle de conflict (codex P2):
        // sessiz replay degil kararli ret.
        var opsiyonelHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 75m, null, "vergi", "g-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", opsiyonelHata.Message);

        // Turetilmis is_gunu da payload'in parcasi — ayni anahtar farkli is
        // gununde sessiz replay uretemez.
        var gunHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 75m, null, "kira", "g-1",
                Simdi.AddDays(1)));
        Assert.Contains("IDEMPOTENCY_CONFLICT", gunHata.Message);

        await islem.CommitAsync();
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task HareketListeleAsync_IsGununeVeSirayaGoreDoner()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        var bugun = KasaHareket.IsGunuTuret(Simdi);
        // 23:30 UTC -> Istanbul'da ertesi gun; defter gun filtrelemesini sinar.
        var gece = new DateTimeOffset(2026, 12, 13, 23, 30, 0, TimeSpan.Zero);
        var yarin = KasaHareket.IsGunuTuret(gece);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();
        await sozlesme.MusteriTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 10m, "Nakit", null, "t-bugun",
            Simdi);
        await sozlesme.MusteriTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 20m, "Nakit", null, "t-yarin",
            gece);
        await islem.CommitAsync();

        await using var oku = new NpgsqlConnection(dize);
        await oku.OpenAsync();
        var bugunListe = await sozlesme.HareketListeleAsync(oku, null, isletme.Id, kasa.Id, bugun);
        var yarinListe = await sozlesme.HareketListeleAsync(oku, null, isletme.Id, kasa.Id, yarin);

        Assert.Single(bugunListe);
        Assert.Equal("t-bugun", bugunListe[0].IdempotencyAnahtari);
        Assert.Equal("MusteriTahsilat", bugunListe[0].Turu);
        Assert.Single(yarinListe);
        Assert.Equal("t-yarin", yarinListe[0].IdempotencyAnahtari);
        Assert.NotEqual(bugun, yarin);
    }

    [Fact]
    public async Task KasaHareket_AppendOnlyVeVardiyaKilit_TriggerlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi);

        // kasa_hareket append-only: tamamlanmis satir degismez/silinemez.
        // TRUNCATE ya trigger'dan P0001 ya da self-FK'dan 0A000 doner.
        foreach (var sql in new[]
        {
            $"UPDATE tup.kasa_hareket SET tutar = 1 WHERE vardiya_id = '{vardiya.Id}'",
            $"DELETE FROM tup.kasa_hareket WHERE vardiya_id = '{vardiya.Id}'",
            "TRUNCATE tup.kasa_hareket",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.True(hata.SqlState is "P0001" or "0A000");
        }

        // Acik vardiyada kayit alani degismez; Kapali'da hicbir update olmaz.
        var acikUpdate = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize, $"UPDATE tup.vardiya SET acilis_devir_tutari = 999 WHERE id = '{vardiya.Id}'"));
        Assert.Equal("P0001", acikUpdate.SqlState);

        await servis.VardiyaKapatAsync(isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi);
        // TRUNCATE ya trigger'dan P0001 ya da fk_kasahareket_vardiya'dan
        // 0A000 doner.
        foreach (var sql in new[]
        {
            $"UPDATE tup.vardiya SET kapanis_zamani = now() WHERE id = '{vardiya.Id}'",
            $"DELETE FROM tup.vardiya WHERE id = '{vardiya.Id}'",
            "TRUNCATE tup.vardiya",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.True(hata.SqlState is "P0001" or "0A000");
        }
    }

    [Fact]
    public async Task KasaTablolari_BilesikFkVeCheckKisitlari_Zorlanir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);

        // fk_kasa_sube: (rastgele isletme_id, gercek sube_id) eslesmez.
        var fkKasa = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.kasa (id, isletme_id, sube_id, ad, durum, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{sube.Id}', 'X', 'Aktif', now(), now())"));
        Assert.Equal("23503", fkKasa.SqlState);

        // fk_vardiya_kasa / fk_kasahareket_vardiya bilesik eslesme zorlanir.
        var fkVardiya = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.vardiya (id, isletme_id, kasa_id, acilis_zamani, acilis_devir_tutari, acan_kullanici_id, durum, idempotency_key) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{Guid.CreateVersion7()}', now(), 0, '{Guid.CreateVersion7()}', 'Acik', 'v-fk')"));
        Assert.Equal("23503", fkVardiya.SqlState);

        var fkHareket = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, yon, tutar, turu, idempotency_key, is_gunu, kayit_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{kasa.Id}', '{Guid.CreateVersion7()}', 'Giris', 10, 'MusteriTahsilat', 'h-fk', CURRENT_DATE, now())"));
        Assert.Equal("23503", fkHareket.SqlState);

        // ck_kasahareket_*: kapali kume disi tur, sifir tutar, v7 disi id.
        foreach (var sql in new[]
        {
            "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, yon, tutar, turu, idempotency_key, is_gunu, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{kasa.Id}', '{vardiya.Id}', 'Giris', 10, 'Hediye', 'c-1', CURRENT_DATE, now())",
            "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, yon, tutar, turu, idempotency_key, is_gunu, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{kasa.Id}', '{vardiya.Id}', 'Giris', 0, 'MusteriTahsilat', 'c-2', CURRENT_DATE, now())",
            "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, yon, tutar, turu, idempotency_key, is_gunu, kayit_zamani) " +
            $"VALUES ('{Guid.NewGuid()}', '{isletme.Id}', '{kasa.Id}', '{vardiya.Id}', 'Giris', 10, 'MusteriTahsilat', 'c-3', CURRENT_DATE, now())",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }

        // ck_vardiya_devir / ck_vardiya_durum kapali kume ve sinirlari zorlar.
        foreach (var sql in new[]
        {
            "INSERT INTO tup.vardiya (id, isletme_id, kasa_id, acilis_zamani, acilis_devir_tutari, acan_kullanici_id, durum, idempotency_key) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{kasa.Id}', now(), -1, '{Guid.CreateVersion7()}', 'Acik', 'v-1')",
            "INSERT INTO tup.vardiya (id, isletme_id, kasa_id, acilis_zamani, acilis_devir_tutari, acan_kullanici_id, durum, idempotency_key) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{kasa.Id}', now(), 0, '{Guid.CreateVersion7()}', 'Yarim', 'v-2')",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    // ---- TBP-144 / SOT-ACC-002 §2.3: musteri tahsilati ----

    [Fact]
    public async Task UygulaAsync_TahsilatSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.TahsilatSurumu);

        Assert.True(await TabloVarMiAsync(dize, "tahsilat"));
        Assert.Equal(19, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_GiderSurumu_TabloyuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.GiderSurumu);

        Assert.True(await TabloVarMiAsync(dize, "gider"));
        Assert.Equal(20, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_KasaOdemeTuruSurumu_KolonuVeKisitleriKurar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);

        // odeme_turu kolonu + ck_kasahareket_odeme kapali-kume kisiti.
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using (var komut = new NpgsqlCommand(
            "SELECT count(*) FROM information_schema.columns " +
            "WHERE table_schema = 'tup' AND table_name = 'kasa_hareket' " +
            "AND column_name = 'odeme_turu' AND is_nullable = 'YES'",
            baglanti))
        {
            Assert.Equal(1L, (long)(await komut.ExecuteScalarAsync())!);
        }

        await using (var komut = new NpgsqlCommand(
            "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, yon, tutar, " +
            "turu, odeme_turu, idempotency_key, is_gunu, kayit_zamani) " +
            "VALUES (@id, @i, @k, NULL, 'Giris', 1, 'SatisTahsilat', 'Havale', 'x', " +
            "CURRENT_DATE, now())",
            baglanti))
        {
            komut.Parameters.AddWithValue("@id", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@i", isletme.Id);
            komut.Parameters.AddWithValue("@k", kasa.Id);
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => komut.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        }

        Assert.Equal(26, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_KasaOdemeTuruSurumu_AdimlariTekrarUygulanabilir()
    {
        // Idempotent koruma kaniti: adim statement'lari tekrar kosulsa
        // ikinci etki uretmez — IF NOT EXISTS/DROP IF EXISTS kolon ve
        // kisit icin, `odeme_turu IS NULL` filtresi backfill icin.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        Guid hareketId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            hareketId = await sozlesme.MusteriTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 70m, "Kart", null, "t-1",
                Simdi);
            await islem.CommitAsync();
        }

        // Adim statement'larini tarih kaydindan bagimsiz yeniden uygula —
        // uygulayici zaten uygulanmis adimi atlar; bu kosul elle tekrar
        // calistirildiginda da sonuc uretmemesini kanitlar.
        var adim = AccountingMigrationAdimlari.Adimlar.Single(
            a => a.SurumId == AccountingMigrationAdimlari.KasaOdemeTuruSurumu);
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            foreach (var sql in adim.SqlKomutlari)
            {
                await using var komut = new NpgsqlCommand(sql, baglanti);
                await komut.ExecuteNonQueryAsync();
            }
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var hareket = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Id == hareketId);
        Assert.Equal("Kart", hareket.OdemeTuru);
    }

    [Fact]
    public async Task TahsilatYazAsync_CariKasaVeMakbuz_AyniCommitteYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        Guid tahsilatId;
        string belgeNo;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sonuc = await sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 750m,
                "Nakit", kullaniciId, "tah-1", Simdi);
            tahsilatId = sonuc.Id;
            belgeNo = sonuc.BelgeNo;
            await islem.CommitAsync();
        }

        Assert.Equal($"TAH-{Simdi.Year:D4}-000001", belgeNo);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var makbuz = await oku.Tahsilatlar.AsNoTracking().SingleAsync();
        Assert.Equal(tahsilatId, makbuz.Id);
        Assert.Equal(TahsilatDurumu.Tamamlandi, makbuz.Durum);
        Assert.Equal(vardiya.Id, makbuz.VardiyaId);
        Assert.Equal(TahsilatOdemeTuru.Nakit, makbuz.OdemeTuru);
        Assert.Equal(KasaHareket.IsGunuTuret(Simdi), makbuz.IsGunu);

        // Sozlesme §2.3: cari Alacak + kasa Giris ayni logical
        // operation kimligiyle bagli — turetilmis anahtar kalibi.
        var cari = await oku.CariHareketler.AsNoTracking().SingleAsync();
        Assert.Equal(CariHareketTuru.Alacak, cari.Turu);
        Assert.Equal(750m, cari.Tutar);
        Assert.Equal($"tahsilat:{tahsilatId}", cari.IdempotencyAnahtari);
        Assert.Equal(belgeNo, cari.BelgeNo);

        var kasa = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Turu == KasaHareketTuru.MusteriTahsilat);
        Assert.Equal(KasaHareketYonu.Giris, kasa.Yon);
        Assert.Equal(vardiya.Id, kasa.VardiyaId);
        Assert.Equal($"tahsilat:{tahsilatId}:kasa", kasa.IdempotencyAnahtari);
        Assert.Equal(belgeNo, kasa.BelgeNo);
        Assert.Equal("Nakit", kasa.OdemeTuru);
        Assert.True(kasa.NakitEtkili);
    }

    [Fact]
    public async Task TahsilatYazAsync_CariVeyaBilinmeyenOdeme_TahsilatTurReddi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        // Sozlesme §2.3: Cari mahsup akisi bu fazda tanimli degil.
        var cariHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 100m,
                "Cari", Guid.CreateVersion7(), "tah-1", Simdi));
        Assert.Contains("TAHSILAT_TUR", cariHata.Message);

        var bilinmeyenHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 100m,
                "Havale", Guid.CreateVersion7(), "tah-2", Simdi));
        Assert.Contains("TAHSILAT_TUR", bilinmeyenHata.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task TahsilatYazAsync_VardiyaVeTutarDogrulamasi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);
        var kasaServis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await kasaServis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        // Vardiya acilmamis kasaya tahsilat yazilmaz (§2.1 zorunlulugu).
        var vardiyaHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, kasa.Id, 100m,
                "Nakit", Guid.CreateVersion7(), "tah-1", Simdi));
        Assert.Contains("VARDIYA_YOK", vardiyaHata.Message);

        var vardiya = await kasaServis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);

        var tutarHata = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, kasa.Id, 0m,
                "Nakit", Guid.CreateVersion7(), "tah-2", Simdi));
        Assert.Contains("TAHSILAT_TUTAR", tutarHata.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task TahsilatYazAsync_ReplayAyniBelgeNo_ConflictFarkliIcerik()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var ilk = await sozlesme.TahsilatYazAsync(
            baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 750m,
            "Nakit", kullaniciId, "tah-1", Simdi);
        var replay = await sozlesme.TahsilatYazAsync(
            baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 750m,
            "Nakit", kullaniciId, "tah-1", Simdi);

        // §4: ayni anahtar + ayni icerik — ayni makbuz ve ayni TAH-*.
        Assert.Equal(ilk.Id, replay.Id);
        Assert.Equal(ilk.BelgeNo, replay.BelgeNo);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 999m,
                "Nakit", kullaniciId, "tah-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", hata.Message);
        await islem.CommitAsync();

        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.tahsilat"));
    }

    [Fact]
    public async Task TahsilatYazAsync_EszamanliAyniAnahtar_KazananinMakbuzuReplayEdilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        // §4 yarisi: iki baglanti ayni intent-key ile yazar;
        // ux_tahsilat_idempotency kaybedeni kazananin makbuzunu replay eder.
        var sozlesme1 = TahsilatSozlesmesiOlustur(tenantBaglami);
        var sozlesme2 = TahsilatSozlesmesiOlustur(tenantBaglami);
        await using var k1 = new NpgsqlConnection(dize);
        await using var k2 = new NpgsqlConnection(dize);
        await k1.OpenAsync();
        await k2.OpenAsync();

        async Task<TahsilatSonucu> Yaz(NpgsqlConnection baglanti, IMusteriTahsilatSozlesmesi sozlesme)
        {
            await using var islem = await baglanti.BeginTransactionAsync();
            var sonuc = await sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 750m,
                "Nakit", kullaniciId, "tah-1", Simdi);
            await islem.CommitAsync();
            return sonuc;
        }

        var sonuclar = await Task.WhenAll(Yaz(k1, sozlesme1), Yaz(k2, sozlesme2));
        Assert.Equal(sonuclar[0].Id, sonuclar[1].Id);
        Assert.Equal(sonuclar[0].BelgeNo, sonuclar[1].BelgeNo);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.tahsilat"));
    }

    [Fact]
    public async Task TahsilatTersYazAsync_TersCariTersKasaVeIptal_TekTxte()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        Guid tahsilatId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sonuc = await sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 750m,
                "Kart", kullaniciId, "tah-1", Simdi);
            tahsilatId = sonuc.Id;
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.TahsilatTersYazAsync(
                baglanti, islem, isletme.Id, tahsilatId, Guid.CreateVersion7(), Simdi.AddHours(2));

            // §2.3/§4: IptalEdildi tahsilat icin ikinci iptal replay no-op.
            await sozlesme.TahsilatTersYazAsync(
                baglanti, islem, isletme.Id, tahsilatId, Guid.CreateVersion7(), Simdi.AddHours(3));
            await islem.CommitAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var makbuz = await oku.Tahsilatlar.AsNoTracking().SingleAsync();
        Assert.Equal(TahsilatDurumu.IptalEdildi, makbuz.Durum);
        Assert.NotNull(makbuz.IptalZamani);

        // INV-FIN-002: ters cari Borc + ters kasa hareketi; orijinal kayitlar
        // silinmez/guncellenmez.
        var cariSatirlar = await oku.CariHareketler.AsNoTracking()
            .OrderBy(h => h.KayitZamani).ToListAsync();
        Assert.Equal(2, cariSatirlar.Count);
        Assert.Equal(CariHareketTuru.Alacak, cariSatirlar[0].Turu);
        Assert.Equal(CariHareketTuru.Borc, cariSatirlar[1].Turu);
        Assert.Equal(cariSatirlar[0].Id, cariSatirlar[1].TersKayitId);

        var kasaSatirlar = await oku.KasaHareketler.AsNoTracking()
            .Where(h => h.Turu != KasaHareketTuru.AcilisDevir)
            .OrderBy(h => h.KayitZamani).ToListAsync();
        Assert.Equal(2, kasaSatirlar.Count);
        Assert.Equal(KasaHareketTuru.MusteriTahsilat, kasaSatirlar[0].Turu);
        Assert.Equal(KasaHareketTuru.TersKayit, kasaSatirlar[1].Turu);
        Assert.Equal(KasaHareketYonu.Cikis, kasaSatirlar[1].Yon);
    }

    [Fact]
    public async Task TahsilatTersYazAsync_OlmayanVeKapaliVardiyali_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);
        var kasaServis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();

        await using (var islem1 = await baglanti.BeginTransactionAsync())
        {
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.TahsilatTersYazAsync(
                    baglanti, islem1, isletme.Id, Guid.CreateVersion7(),
                    Guid.CreateVersion7(), Simdi));
            Assert.Contains("TAHSILAT_YOK", hata.Message);
            await islem1.RollbackAsync();
        }

        Guid tahsilatId;
        await using (var islem2 = await baglanti.BeginTransactionAsync())
        {
            var sonuc = await sozlesme.TahsilatYazAsync(
                baglanti, islem2, isletme.Id, musteri.Id, vardiya.KasaId, 100m,
                "Nakit", Guid.CreateVersion7(), "tah-1", Simdi);
            tahsilatId = sonuc.Id;
            await islem2.CommitAsync();
        }

        // Kapali vardiyaya ters satir dusmez — duzeltme gun sonu akisina
        // aittir (ters kasa VARDIYA_DURUM ile tx'i tamamen geri alir).
        await kasaServis.VardiyaKapatAsync(isletme.Id, vardiya.Id, Guid.CreateVersion7(), Simdi);
        await using (var islem3 = await baglanti.BeginTransactionAsync())
        {
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.TahsilatTersYazAsync(
                    baglanti, islem3, isletme.Id, tahsilatId, Guid.CreateVersion7(), Simdi));
            Assert.Contains("VARDIYA_DURUM", hata.Message);
            await islem3.RollbackAsync();
        }
    }

    [Fact]
    public async Task TahsilatKilit_TriggerIleDegismezVeSilinemez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.TahsilatYazAsync(
                baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 100m,
                "Nakit", Guid.CreateVersion7(), "tah-1", Simdi);
            await islem.CommitAsync();
        }

        // Kayit alani update'i trigger'da reddedilir.
        var guncelle = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize, "UPDATE tup.tahsilat SET tutar = 999 WHERE isletme_id = " +
                $"'{isletme.Id}'"));
        Assert.Equal("P0001", guncelle.SqlState);

        // Makbuz silinemez.
        var sil = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize, $"DELETE FROM tup.tahsilat WHERE isletme_id = '{isletme.Id}'"));
        Assert.Equal("P0001", sil.SqlState);
    }

    [Fact]
    public async Task TahsilatListeleAsync_KasaVeGuneGoreSiraliDoner()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, musteri, vardiya) = await TahsilatSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = TahsilatSozlesmesiOlustur(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();
        var birinci = await sozlesme.TahsilatYazAsync(
            baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 100m,
            "Nakit", Guid.CreateVersion7(), "tah-1", Simdi);
        var ikinci = await sozlesme.TahsilatYazAsync(
            baglanti, islem, isletme.Id, musteri.Id, vardiya.KasaId, 200m,
            "Banka", Guid.CreateVersion7(), "tah-2", Simdi.AddMinutes(5));

        var liste = await sozlesme.TahsilatListeleAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, KasaHareket.IsGunuTuret(Simdi));
        Assert.Equal(new[] { birinci.Id, ikinci.Id }, liste.Select(s => s.Id));
        Assert.Equal("Nakit", liste[0].OdemeTuru);
        Assert.Equal("Banka", liste[1].OdemeTuru);
        Assert.Equal("Tamamlandi", liste[0].Durum);

        // Baska gun ve baska kasa bos doner.
        Assert.Empty(await sozlesme.TahsilatListeleAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId,
            KasaHareket.IsGunuTuret(Simdi).AddDays(1)));
        Assert.Empty(await sozlesme.TahsilatListeleAsync(
            baglanti, islem, isletme.Id, Guid.CreateVersion7(), KasaHareket.IsGunuTuret(Simdi)));
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GiderYazAsync_KayitVeKasaCikisi_AyniCommitteYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        Guid giderId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sonuc = await sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Yakit", 450m,
                "Arac yakiti", kullaniciId, "gdr-1", Simdi);
            giderId = sonuc.Id;
            await islem.CommitAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kayit = await oku.Giderler.AsNoTracking().SingleAsync();
        Assert.Equal(giderId, kayit.Id);
        Assert.Equal(GiderDurumu.Kaydedildi, kayit.Durum);
        Assert.Equal(GiderTuru.Yakit, kayit.Turu);
        Assert.Equal(450m, kayit.Tutar);
        Assert.Equal("Arac yakiti", kayit.Aciklama);
        Assert.Equal(vardiya.Id, kayit.VardiyaId);
        Assert.Equal(KasaHareket.IsGunuTuret(Simdi), kayit.IsGunu);

        // Sozlesme §2.4: kasa cikis hareketi GiderOdemesi turuyle ayni
        // tx'te; belge no uretilmez (§5 defer).
        var kasa = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Turu == KasaHareketTuru.GiderOdemesi);
        Assert.Equal(KasaHareketYonu.Cikis, kasa.Yon);
        Assert.Equal(450m, kasa.Tutar);
        Assert.Equal(vardiya.Id, kasa.VardiyaId);
        Assert.Equal($"gider:{giderId}:kasa", kasa.IdempotencyAnahtari);
        Assert.Null(kasa.BelgeNo);
        Assert.Equal("Arac yakiti", kasa.Aciklama);
    }

    [Fact]
    public async Task GiderYazAsync_OperasyonAyariYoksa_GiderYetkiReddi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        // Ayar satiri bilincli kurulmaz — §2.4 fail-closed kurali.
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(
            dize, tenantBaglami, ayarlariKur: false);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Kira", 1000m,
                null, Guid.CreateVersion7(), "gdr-1", Simdi));
        Assert.Contains("GIDER_YETKI", hata.Message);
        await islem.RollbackAsync();

        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.gider"));
    }

    [Fact]
    public async Task GiderYazAsync_VardiyaVeTurDogrulamasi()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        await OperasyonAyarlariKurAsync(dize, tenantBaglami, isletme);
        var kasaServis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await kasaServis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        // Vardiya acilmamis kasaya gider yazilmaz (§2.1 zorunlulugu).
        var vardiyaHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, "Kira", 1000m,
                null, Guid.CreateVersion7(), "gdr-1", Simdi));
        Assert.Contains("VARDIYA_YOK", vardiyaHata.Message);

        // Kapali kume disi tur kararli reddedilir (§2.4); sayisal
        // string tanimdisi enum uretir — ayni ret uygulanir.
        var turHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, "Serbest", 1000m,
                null, Guid.CreateVersion7(), "gdr-2", Simdi));
        Assert.Contains("GIDER_TUR", turHata.Message);

        var sayisalHata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, "99", 1000m,
                null, Guid.CreateVersion7(), "gdr-2b", Simdi));
        Assert.Contains("GIDER_TUR", sayisalHata.Message);

        var tutarHata = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, "Kira", 0m,
                null, Guid.CreateVersion7(), "gdr-3", Simdi));
        Assert.Contains("GIDER_TUTAR", tutarHata.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GiderYazAsync_DigerTuruAciklamaZorunlu()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        // Sozlesme §2.4: 'Diger' turu aciklama zorunludur.
        var hata = await Assert.ThrowsAsync<ArgumentException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Diger", 75m,
                null, Guid.CreateVersion7(), "gdr-1", Simdi));
        Assert.Contains("GIDER_ACIKLAMA", hata.Message);

        // Kapanan kapali kume: kisit DB'de de zorlanir.
        var disaridan = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.gider (id, isletme_id, kasa_id, vardiya_id, turu, tutar, " +
                "aciklama, durum, idempotency_key, kaydeden_kullanici_id, kayit_zamani, is_gunu) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{vardiya.KasaId}', " +
                $"'{vardiya.Id}', 'Diger', 75, NULL, 'Kaydedildi', 'gdr-db-1', " +
                $"'{Guid.CreateVersion7()}', now(), current_date)"));
        Assert.Equal("23514", disaridan.SqlState);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GiderYazAsync_ReplayAyniKayit_ConflictFarkliIcerik()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var ilk = await sozlesme.GiderYazAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, "Personel", 2000m,
            "Maas avansi", kullaniciId, "gdr-1", Simdi);

        // Ayni anahtar + ayni icerik: replay ayni kaydi dondurur.
        var replay = await sozlesme.GiderYazAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, "Personel", 2000m,
            "Maas avansi", kullaniciId, "gdr-1", Simdi);
        Assert.Equal(ilk.Id, replay.Id);

        // Ayni anahtar + farkli icerik: kararli conflict.
        var conflict = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Personel", 2500m,
                "Maas avansi", kullaniciId, "gdr-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", conflict.Message);

        var farkliAciklama = await Assert.ThrowsAsync<InvalidOperationException>(
            () => sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Personel", 2000m,
                "Farkli aciklama", kullaniciId, "gdr-1", Simdi));
        Assert.Contains("IDEMPOTENCY_CONFLICT", farkliAciklama.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GiderTersYazAsync_TersKasaVeIptal_TekTxte()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        Guid giderId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            giderId = (await sozlesme.GiderYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, "Bakim", 300m,
                "Pompa bakimi", kullaniciId, "gdr-1", Simdi)).Id;
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.GiderTersYazAsync(
                baglanti, islem, isletme.Id, giderId, Guid.CreateVersion7(), Simdi);
            await islem.CommitAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kayit = await oku.Giderler.AsNoTracking().SingleAsync();
        Assert.Equal(GiderDurumu.IptalEdildi, kayit.Durum);
        Assert.NotNull(kayit.IptalZamani);
        Assert.NotNull(kayit.IptalEdenKullaniciId);

        // INV-FIN-002: orijinal cikisa bagli tek ters satir (Giris yonlu).
        var hareketler = await oku.KasaHareketler.AsNoTracking()
            .Where(h => h.Turu == KasaHareketTuru.GiderOdemesi ||
                        h.Turu == KasaHareketTuru.TersKayit)
            .ToListAsync();
        Assert.Equal(2, hareketler.Count);
        var ters = hareketler.Single(h => h.Turu == KasaHareketTuru.TersKayit);
        Assert.Equal(KasaHareketYonu.Giris, ters.Yon);
        Assert.Equal(300m, ters.Tutar);
        Assert.Equal($"gider-ters:{giderId}", ters.IdempotencyAnahtari);

        // Ikinci iptal durum bariyeri replay'i — etkisiz.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.GiderTersYazAsync(
                baglanti, islem, isletme.Id, giderId, Guid.CreateVersion7(), Simdi);
            await islem.CommitAsync();
        }

        await using var oku2 = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(
            2,
            await oku2.KasaHareketler.AsNoTracking()
                .CountAsync(h => h.Turu == KasaHareketTuru.GiderOdemesi ||
                                 h.Turu == KasaHareketTuru.TersKayit));
    }

    [Fact]
    public async Task GiderListeleAsync_KasaVeGunBazliSiraliDoner()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var sozlesme = new GiderSozlesmeUyarlayici(tenantBaglami);
        var kullaniciId = Guid.CreateVersion7();

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        await sozlesme.GiderYazAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, "Kira", 1000m,
            null, kullaniciId, "gdr-1", Simdi);
        await sozlesme.GiderYazAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, "VergiResmi", 250m,
            "Damga vergisi", kullaniciId, "gdr-2", Simdi.AddMinutes(5));

        var satirlar = await sozlesme.GiderListeleAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId, KasaHareket.IsGunuTuret(Simdi));
        Assert.Equal(2, satirlar.Count);
        Assert.Equal("Kira", satirlar[0].Turu);
        Assert.Equal("VergiResmi", satirlar[1].Turu);
        Assert.Equal("Kaydedildi", satirlar[0].Durum);

        // Baska gun ve baska kasa bos doner.
        Assert.Empty(await sozlesme.GiderListeleAsync(
            baglanti, islem, isletme.Id, vardiya.KasaId,
            KasaHareket.IsGunuTuret(Simdi).AddDays(1)));
        Assert.Empty(await sozlesme.GiderListeleAsync(
            baglanti, islem, isletme.Id, Guid.CreateVersion7(), KasaHareket.IsGunuTuret(Simdi)));
        await islem.RollbackAsync();
    }

    // ----- TBP-147: gun sonu sayim / fark / onay (sozlesme §2.6) -----

    [Fact]
    public async Task UygulaAsync_GunSonuSurumu_TabloyuVeKisitleriKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.GunSonuSurumu);

        Assert.True(await TabloVarMiAsync(dize, "gun_sonu"));
        Assert.Equal(22, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task SayimYazAsync_KabulSenaryosu_FarkSifirVeAyriKirilim()
    {
        // Sozlesme §2.6 kabul senaryosu: 100 acilis + 30 nakit satis +
        // 70 kart + 50 banka - 20 nakit gider → beklenen 110, kart/banka
        // ayri kirilim; 110 sayilirsa fark 0 ve tek adimda Kapali.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        await OperasyonAyarlariKurAsync(dize, tenantBaglami, isletme);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 30m, "Nakit", "SAT-1",
                "kasa-satis:s1:1", Simdi);
            await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 70m, "Kart", "SAT-1",
                "kasa-satis:s1:2", Simdi);
            await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 50m, "Banka", "SAT-1",
                "kasa-satis:s1:3", Simdi);
            await kasaSozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 20m, null, null,
                "gider-1", Simdi);
            await islem.CommitAsync();
        }

        var sayimYapan = Guid.CreateVersion7();
        GunSonuSonucu sayim;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            sayim = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, isGunu, 110m, sayimYapan);
            await islem.CommitAsync();
        }

        Assert.Equal(110m, sayim.BeklenenNakit);
        Assert.Equal(70m, sayim.KartToplami);
        Assert.Equal(50m, sayim.BankaToplami);
        Assert.Equal(0m, sayim.Fark);
        Assert.Equal("Acik", sayim.Durum);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var kapali = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, kasa.Id, isGunu, sayimYapan);
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }

        await using (var oku = BaglamOlustur(dize, tenantBaglami))
        {
            Assert.Equal(VardiyaDurumu.Kapali, (await oku.Vardiyalar
                .AsNoTracking().SingleAsync(v => v.Id == vardiya.Id)).Durum);
            Assert.Equal(110m, (await oku.Vardiyalar.AsNoTracking()
                .SingleAsync(v => v.Id == vardiya.Id)).KapanisBeklenenTutari);
        }

        // Fark 0 — SayimFarki satiri yazilmaz.
        Assert.Equal(0, await KayitSayisiAsync(
            dize, "tup.kasa_hareket WHERE turu = 'SayimFarki'"));
    }

    [Fact]
    public async Task SayimVeOnay_FarkOnayiZorunlu_ZincirVeDefter()
    {
        // §2.6 adim 2-3: fark != 0 + onay zorunlu → FarkOnayiBekliyor;
        // GunKapat atlanamaz; onay sayimci disi kullaniciyla Kapali'ya
        // ceker ve fark SayimFarki satiriyla deftere yazilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);
        var sayimYapan = Guid.CreateVersion7();
        var onaylayan = Guid.CreateVersion7();

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sayim = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 5m, sayimYapan);
            Assert.Equal("FarkOnayiBekliyor", sayim.Durum);
            Assert.Equal(5m, sayim.Fark);
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var ret = await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.GunKapatAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, sayimYapan));
            Assert.Contains("GUN_SONU_ONAY_GEREKLI", ret.Message);
            await islem.RollbackAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var yetki = await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.FarkOnaylaAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, sayimYapan));
            Assert.Contains("FARK_ONAY_YETKI", yetki.Message);
            await islem.RollbackAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var kapali = await gunSonu.FarkOnaylaAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, onaylayan);
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }

        // Fark satiri: fazla 5 → Giris, odeme_turu NULL, turetilmis anahtar.
        await using (var oku = BaglamOlustur(dize, tenantBaglami))
        {
            var farkSatiri = await oku.KasaHareketler.AsNoTracking()
                .SingleAsync(h => h.Turu == KasaHareketTuru.SayimFarki);
            Assert.Equal(KasaHareketYonu.Giris, farkSatiri.Yon);
            Assert.Equal(5m, farkSatiri.Tutar);
            Assert.Null(farkSatiri.OdemeTuru);
            Assert.Equal(
                $"gun-sonu-fark:{vardiya.KasaId}:{isGunu:yyyy-MM-dd}",
                farkSatiri.IdempotencyAnahtari);
            Assert.Equal(VardiyaDurumu.Kapali, (await oku.Vardiyalar.AsNoTracking()
                .SingleAsync(v => v.Id == vardiya.Id)).Durum);
        }

        // SayimFarki beklenene girmez — sonraki okuma 0 kalir.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            var beklenen = await gunSonu.BeklenenKasaAsync(
                baglanti, null, isletme.Id, vardiya.KasaId, isGunu);
            Assert.Equal(0m, beklenen.BeklenenNakit);
        }
    }

    [Fact]
    public async Task SayimVeOnay_EksikFark_CikisYonundeSayimFarki()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);

        // Bekleneni 20 yap: 20 nakit satis tahsilati.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, vardiya.Id, 20m, "Nakit",
                null, "kasa-satis:s1:1", Simdi);
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 10m,
                Guid.CreateVersion7());
            var kapali = await gunSonu.FarkOnaylaAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu,
                Guid.CreateVersion7());
            Assert.Equal("Kapali", kapali.Durum);
            Assert.Equal(-10m, kapali.Fark);
            await islem.CommitAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var farkSatiri = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Turu == KasaHareketTuru.SayimFarki);
        Assert.Equal(KasaHareketYonu.Cikis, farkSatiri.Yon);
        Assert.Equal(10m, farkSatiri.Tutar);
    }

    [Fact]
    public async Task GunKapatAsync_BaskaGununAcikVardiyasi_Kapanmaz()
    {
        // §2.6 adim 3: kapanis yalniz o (kasa, is_gunu)'ne ait acik
        // vardiyayi kapatir — vardiyanin gunu acilis_zamani'nin Istanbul
        // tarihidir; baska gunde acilan vardiya calisirken kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var dun = KasaHareket.IsGunuTuret(Simdi).AddDays(-1);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, dun, 0m,
                Guid.CreateVersion7());
            var kapali = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, dun,
                Guid.CreateVersion7());
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }

        // Bugun acilan vardiya (acilis gune ait degil) Acik kalir.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(VardiyaDurumu.Acik, (await oku.Vardiyalar.AsNoTracking()
            .SingleAsync(v => v.Id == vardiya.Id)).Durum);
    }

    [Fact]
    public async Task SayimYazAsync_ReplayConflictVeKapaliGunKurallari()
    {
        // §2.6 tekrar kurallari: ayni tutar replay; acikta farkli tutar
        // conflict; kapalida ayni replay, farkli GUN_KAPALI.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);
        var sayimYapan = Guid.CreateVersion7();

        GunSonuSonucu ilk;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            ilk = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 0m, sayimYapan);
            var replay = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 0m, sayimYapan);
            Assert.Equal(ilk.Id, replay.Id);

            var conflict = await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.SayimYazAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 50m, sayimYapan));
            Assert.Contains("GUN_SONU_IDEMPOTENCY_CONFLICT", conflict.Message);
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, sayimYapan);
            await islem.CommitAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var kapaliReplay = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 0m, sayimYapan);
            Assert.Equal(ilk.Id, kapaliReplay.Id);
            Assert.Equal("Kapali", kapaliReplay.Durum);

            var kapali = await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.SayimYazAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 50m, sayimYapan));
            Assert.Contains("GUN_KAPALI", kapali.Message);
            await islem.RollbackAsync();
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    public async Task SayimYazAsync_YalnizFarkVarsaTekOlayYazar(int sayilan, int beklenenOlay)
    {
        // TBP-185: fark 0 ise uyusmazlik yoktur; replay ikinci olay uretmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);

        GunSonuSonucu sayim;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            sayim = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, sayilan,
                Guid.CreateVersion7());
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, sayilan,
                Guid.CreateVersion7());
            await islem.CommitAsync();
        }

        Assert.Equal(beklenenOlay, await KayitSayisiAsync(dize, "tup.gun_sonu_olay"));
        Assert.Equal(beklenenOlay, await KayitSayisiAsync(
            dize,
            "tup.gun_sonu_olay WHERE olay_adi = 'DayCloseDifferenceDetected' " +
            "AND schema_revision = 1 AND kaynak_version = 1 " +
            $"AND isletme_id = '{isletme.Id}' AND kaynak_id = '{sayim.Id}'"));
    }

    [Fact]
    public async Task SayimYazAsync_GeriAlinirsa_OlayKalmaz()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await new GunSonuSozlesmeUyarlayici().SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId,
                KasaHareket.IsGunuTuret(Simdi), 5m, Guid.CreateVersion7());
            await islem.RollbackAsync();
        }

        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.gun_sonu"));
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.gun_sonu_olay"));
    }

    [Fact]
    public async Task GunSonuOlay_GuncellemeVeSilmeReddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await new GunSonuSozlesmeUyarlayici().SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId,
                KasaHareket.IsGunuTuret(Simdi), 5m, Guid.CreateVersion7());
            await islem.CommitAsync();
        }

        foreach (var sql in new[]
        {
            "UPDATE tup.gun_sonu_olay SET kaynak_version = 9",
            "DELETE FROM tup.gun_sonu_olay",
            "TRUNCATE tup.gun_sonu_olay",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => KomutCalistirAsync(dize, sql));
            Assert.Equal(PostgresErrorCodes.RaiseException, hata.SqlState);
        }
    }

    [Fact]
    public async Task SayimYazAsync_AyarSatiriYoksa_GunSonuYetkiFailClosed()
    {
        // §2.6 + §4 fail-closed: isletme_operasyon_ayarlari satiri yoksa
        // fark-onay politikasi cozulemez — sayim yazilmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(
            dize, tenantBaglami, ayarlariKur: false);
        var gunSonu = new GunSonuSozlesmeUyarlayici();

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();
        var ret = await Assert.ThrowsAsync<InvalidOperationException>(
            () => gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId,
                KasaHareket.IsGunuTuret(Simdi), 0m, Guid.CreateVersion7()));
        Assert.Contains("GUN_SONU_YETKI", ret.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GunKapatVeFarkOnayla_DurumBariyerleri()
    {
        // Sayim yokken GUN_SONU_YOK; Acik kayitta FarkOnayla
        // GUN_SONU_DURUM; sayim-fark-politikasi kapaliysa GunKapat tek
        // adimda Kapali'ya ceker.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);
        var kullanici = Guid.CreateVersion7();

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            Assert.Contains("GUN_SONU_YOK", (await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.GunKapatAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, kullanici))).Message);
            Assert.Contains("GUN_SONU_YOK", (await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.FarkOnaylaAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, kullanici))).Message);
            await islem.RollbackAsync();
        }

        // Politika kapali: fark != 0 bile Acik acilir, GunKapat kapatir.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                "UPDATE tup.isletme_operasyon_ayarlari " +
                "SET gun_sonu_fark_onayi_zorunlu = false WHERE isletme_id = @i",
                baglanti);
            komut.Parameters.AddWithValue("@i", isletme.Id);
            await komut.ExecuteNonQueryAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sayim = await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 5m, kullanici);
            Assert.Equal("Acik", sayim.Durum);

            var durum = await Assert.ThrowsAsync<InvalidOperationException>(
                () => gunSonu.FarkOnaylaAsync(
                    baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, kullanici));
            Assert.Contains("GUN_SONU_DURUM", durum.Message);

            var kapali = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, kullanici);
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }
    }

    [Fact]
    public async Task SayimYazAsync_PasifVeyaYokKasa_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        var yok = await Assert.ThrowsAsync<InvalidOperationException>(
            () => gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, Guid.CreateVersion7(), isGunu, 0m,
                Guid.CreateVersion7()));
        Assert.Contains("KASA_YOK", yok.Message);
        await islem.RollbackAsync();
    }

    [Fact]
    public async Task GunSonuKilit_KapaliKayitVeWriteOnceAlanlariKorur()
    {
        // §2.7: gun_sonu kaydinda yalniz durum ve fark_onay alanlari
        // tanimli gecislerle degisir; sayim/snapshot write-once'tur,
        // silme yasaktir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using (var islem = await baglanti.BeginTransactionAsync())
        {
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, isGunu, 0m,
                Guid.CreateVersion7());
            await islem.CommitAsync();
        }

        await using (var komut = new NpgsqlCommand(
            "UPDATE tup.gun_sonu SET sayilan_tutar = 99 WHERE kasa_id = @k", baglanti))
        {
            komut.Parameters.AddWithValue("@k", vardiya.KasaId);
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => komut.ExecuteNonQueryAsync());
            Assert.Contains("GUN_SONU_KILIT", hata.MessageText);
        }

        await using (var komut = new NpgsqlCommand(
            "DELETE FROM tup.gun_sonu WHERE kasa_id = @k", baglanti))
        {
            komut.Parameters.AddWithValue("@k", vardiya.KasaId);
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => komut.ExecuteNonQueryAsync());
            Assert.Contains("GUN_SONU_KILIT", hata.MessageText);
        }
    }

    [Fact]
    public async Task UygulaAsync_GunSonuSurumu_AdimlariTekrarUygulanabilir()
    {
        // Idempotent koruma: adim statement'lari tekrar kosulsa ikinci
        // etki uretmez (IF NOT EXISTS, CREATE OR REPLACE FUNCTION,
        // DROP/CREATE TRIGGER).
        var dize = await BosTenantVeritabaniAsync();
        var adim = AccountingMigrationAdimlari.Adimlar.Single(
            a => a.SurumId == AccountingMigrationAdimlari.GunSonuSurumu);
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            foreach (var sql in adim.SqlKomutlari)
            {
                await using var komut = new NpgsqlCommand(sql, baglanti);
                await komut.ExecuteNonQueryAsync();
            }
        }

        Assert.True(await TabloVarMiAsync(dize, "gun_sonu"));
    }

    [Fact]
    public async Task UygulaAsync_KapaliDonemKilidiSurumu_AdimlariTekrarUygulanabilir()
    {
        // Idempotent koruma: CREATE OR REPLACE FUNCTION + DROP/CREATE
        // TRIGGER statement'lari tekrar kosulsa ikinci etki uretmez.
        var dize = await BosTenantVeritabaniAsync();
        var adim = AccountingMigrationAdimlari.Adimlar.Single(
            a => a.SurumId == AccountingMigrationAdimlari.KapaliDonemKilidiSurumu);
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            foreach (var sql in adim.SqlKomutlari)
            {
                await using var komut = new NpgsqlCommand(sql, baglanti);
                await komut.ExecuteNonQueryAsync();
            }
        }

        Assert.True(await TabloVarMiAsync(dize, "gun_sonu"));
    }

    [Fact]
    public async Task GunKilit_KapaliGuneHareketVeVardiya_GunKapaliReddeder()
    {
        // §2.6 adim 4: (kasa, is_gunu)'nin gun_sonu kaydi Kapali ise o
        // gune kasa_hareket ve vardiya insert'i GUN_KAPALI ile reddedilir;
        // acik gune yazim ise gecer.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var bugun = KasaHareket.IsGunuTuret(Simdi);
        var dun = bugun.AddDays(-1);

        // Dun'e ait bir hareket yaz (gun henuz acik), sonra gunu kapat —
        // kapanis yalniz dun'un vardiya baglamini kapatir; bugun acilan
        // vardiya Acik kalir (TBP-147 codex fix'i).
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, vardiya.Id, 50m, "Nakit",
                null, "kasa-satis:dun:1", Simdi.AddDays(-1));
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, dun, 50m,
                Guid.CreateVersion7());
            var kapali = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, dun,
                Guid.CreateVersion7());
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }

        // Kapali gune kasa_hareket insert'i → GUN_KAPALI.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, " +
                "yon, tutar, turu, aciklama, idempotency_key, is_gunu, kayit_zamani) " +
                "VALUES (@id, @i, @k, NULL, 'Giris', 10, 'KasayaGiris', 'x', 'kilit-test', @g, @z)",
                baglanti);
            komut.Parameters.AddWithValue("@id", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@i", isletme.Id);
            komut.Parameters.AddWithValue("@k", vardiya.KasaId);
            komut.Parameters.AddWithValue("@g", dun);
            komut.Parameters.AddWithValue("@z", Simdi.AddDays(-1));
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => komut.ExecuteNonQueryAsync());
            Assert.Contains("GUN_KAPALI", hata.MessageText);
        }

        // Kapali gune vardiya insert'i → GUN_KAPALI (vardiyanin gunu
        // acilis_zamani'nin Istanbul tarihidir).
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                "INSERT INTO tup.vardiya (id, isletme_id, kasa_id, acilis_zamani, " +
                "acilis_devir_tutari, acan_kullanici_id, durum, idempotency_key) " +
                "VALUES (@id, @i, @k, @a, 0, @u, 'Kapali', 'kilit-vardiya-test')",
                baglanti);
            komut.Parameters.AddWithValue("@id", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@i", isletme.Id);
            komut.Parameters.AddWithValue("@k", vardiya.KasaId);
            komut.Parameters.AddWithValue("@a", Simdi.AddDays(-1));
            komut.Parameters.AddWithValue("@u", Guid.CreateVersion7());
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => komut.ExecuteNonQueryAsync());
            Assert.Contains("GUN_KAPALI", hata.MessageText);
        }

        // Acik gune yazim gecer — ayni kasaya bugunun hareketi.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var yeni = await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, vardiya.Id, 30m, "Nakit",
                null, "kasa-satis:bugun:1", Simdi);
            Assert.NotEqual(Guid.Empty, yeni);
            await islem.CommitAsync();
        }
    }

    [Fact]
    public async Task GunKilit_KapanisYarisi_KilitBeklerVeCommitSonrasiReddeder()
    {
        // §2.6 adim 4 kilit semantigi: trigger gun_sonu satirini FOR
        // UPDATE kilitler — kapanis tx'i commit'lenmeden giden hareket
        // bekler; commit sonrasi GUN_KAPALI alir, sessizce kapali gune
        // dusmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var bugun = KasaHareket.IsGunuTuret(Simdi);

        // Sayim once commit'lenir — gun_sonu satiri gorunur Acik kayit.
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, bugun, 0m,
                Guid.CreateVersion7());
            await islem.CommitAsync();
        }

        // tx1: gunu kapatiyor ama henuz commit'lemiyor — gun_sonu satir
        // kilidi tx1'de.
        var kapanan = new NpgsqlConnection(dize);
        await kapanan.OpenAsync();
        var kapanisIslem = await kapanan.BeginTransactionAsync();
        await gunSonu.GunKapatAsync(
            kapanan, kapanisIslem, isletme.Id, vardiya.KasaId, bugun,
            Guid.CreateVersion7());

        // tx2: ayni gune hareket — trigger FOR UPDATE tx1'i bekler.
        var bekleyen = Task.Run(async () =>
        {
            await using var baglanti = new NpgsqlConnection(dize);
            await baglanti.OpenAsync();
            await using var komut = new NpgsqlCommand(
                "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, " +
                "yon, tutar, turu, aciklama, idempotency_key, is_gunu, kayit_zamani) " +
                "VALUES (@id, @i, @k, NULL, 'Giris', 10, 'KasayaGiris', 'x', 'yaris-test', @g, @z)",
                baglanti);
            komut.Parameters.AddWithValue("@id", Guid.CreateVersion7());
            komut.Parameters.AddWithValue("@i", isletme.Id);
            komut.Parameters.AddWithValue("@k", vardiya.KasaId);
            komut.Parameters.AddWithValue("@g", bugun);
            komut.Parameters.AddWithValue("@z", Simdi);
            await komut.ExecuteNonQueryAsync();
        });

        // Kilidin beklettigini kanitla: kapanis commit'lenmeden yazim bitmez.
        var erken = await Task.WhenAny(bekleyen, Task.Delay(TimeSpan.FromSeconds(3)));
        Assert.NotSame(bekleyen, erken);
        await kapanisIslem.CommitAsync();

        var hata = await Assert.ThrowsAsync<PostgresException>(() => bekleyen);
        Assert.Contains("GUN_KAPALI", hata.MessageText);
        await kapanan.DisposeAsync();
    }

    [Fact]
    public async Task GunKapatAsync_EszamanliIkiKapanis_TekKazananDigeriReplay()
    {
        // §4 concurrent close oracle'i: iki tx ayni (kasa, is_gunu)'nu
        // kapatir — kaybeden kasa/gun_sonu kilidinde bekler, commit
        // sonrasi Kapali kaydi replay eder; ikinci kapanis etkisi yok.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var bugun = KasaHareket.IsGunuTuret(Simdi);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, bugun, 0m,
                Guid.CreateVersion7());
            await islem.CommitAsync();
        }

        // tx1: gunu kapatiyor ama commit'lemiyor — kasa + gun_sonu
        // satir kilitleri tx1'de.
        var kapanan = new NpgsqlConnection(dize);
        await kapanan.OpenAsync();
        var kapanisIslem = await kapanan.BeginTransactionAsync();
        var ilk = await gunSonu.GunKapatAsync(
            kapanan, kapanisIslem, isletme.Id, vardiya.KasaId, bugun,
            Guid.CreateVersion7());
        Assert.Equal("Kapali", ilk.Durum);

        // tx2: ayni gune kapanis — kasa kilidinde tx1'i bekler.
        var ikinci = Task.Run(async () =>
        {
            await using var baglanti = new NpgsqlConnection(dize);
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var sonuc = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, bugun,
                Guid.CreateVersion7());
            await islem.CommitAsync();
            return sonuc;
        });

        // Kilidin beklettigini kanitla: tx1 commit'lenmeden tx2 donmez.
        var erken = await Task.WhenAny(ikinci, Task.Delay(TimeSpan.FromSeconds(3)));
        Assert.NotSame(ikinci, erken);
        await kapanisIslem.CommitAsync();

        var replay = await ikinci;
        Assert.Equal(ilk.Id, replay.Id);
        Assert.Equal("Kapali", replay.Durum);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.gun_sonu"));
        await kapanan.DisposeAsync();
    }

    [Fact]
    public async Task DuzeltmeKaydiYazAsync_KapaliGuneAitHata_AcikGuneDuzBelgeliTersYazar()
    {
        // §3: gecmis gunun hatasi acik gune DUZ-* belgeli TersKayit ile
        // duzeltilir — orijinal degismez, kapali vardiyanin snapshot'i
        // bozulmaz; replay ayni kimligi, farkli icerik conflict,
        // ikinci farkli-anahtarli duzeltme mevcut tersi dondurur.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var belgeNo = new BelgeNumaraSozlesmeUyarlayici();
        var bugun = KasaHareket.IsGunuTuret(Simdi);

        // Orijinal hareket bugunun vardiyasina, sonra gunu kapat.
        Guid orijinalId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            orijinalId = await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, vardiya.Id, 70m, "Nakit",
                null, "kasa-satis:o:1", Simdi);
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, bugun, 70m,
                Guid.CreateVersion7());
            var kapali = await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, bugun,
                Guid.CreateVersion7());
            Assert.Equal("Kapali", kapali.Durum);
            await islem.CommitAsync();
        }

        // TersKayitYazAsync kapali vardiyayi reddeder — duzeltme yolu
        // acik gune yazacak. Yarin icin yeni vardiya ac.
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var yarinVardiya = await servis.KasaAcisAsync(
            isletme.Id, vardiya.KasaId, 0m, Guid.CreateVersion7(), "acis-2",
            Simdi.AddDays(1));

        var duzNo = string.Empty;
        Guid tersId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            duzNo = await belgeNo.SonrakiDuzeltmeNumarasiAsync(
                baglanti, islem, isletme.Id, Simdi.AddDays(1).Year);
            Assert.StartsWith("DUZ-", duzNo);
            tersId = await kasaSozlesme.DuzeltmeKaydiYazAsync(
                baglanti, islem, isletme.Id, orijinalId, duzNo,
                "Fazla tahsilat duzeltmesi", "duz-1", Simdi.AddDays(1));

            // Replay: ayni anahtar + ayni icerik ayni kimligi doner.
            var replay = await kasaSozlesme.DuzeltmeKaydiYazAsync(
                baglanti, islem, isletme.Id, orijinalId, duzNo,
                "Fazla tahsilat duzeltmesi", "duz-1", Simdi.AddDays(1));
            Assert.Equal(tersId, replay);

            // Conflict: ayni anahtar farkli belge no → IDEMPOTENCY_CONFLICT.
            var conflict = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, orijinalId, "DUZ-2099-999999",
                    "x", "duz-1", Simdi.AddDays(1)));
            Assert.Contains("IDEMPOTENCY_CONFLICT", conflict.Message);

            // Ayni anahtar + ayni belge/gun ama farkli aciklama da conflict —
            // replay icerigi kismen uyusamazsa sessiz gecmez.
            var aciklamaConflict = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, orijinalId, duzNo,
                    "degisen aciklama", "duz-1", Simdi.AddDays(1)));
            Assert.Contains("IDEMPOTENCY_CONFLICT", aciklamaConflict.Message);

            // Tek-ters dedup: farkli anahtar ama birebir ayni icerik
            // (belge/aciklama/gun) → mevcut tersi doner.
            var ikinci = await kasaSozlesme.DuzeltmeKaydiYazAsync(
                baglanti, islem, isletme.Id, orijinalId, duzNo,
                "Fazla tahsilat duzeltmesi", "duz-2", Simdi.AddDays(1));
            Assert.Equal(tersId, ikinci);

            // Codex P1: farkli anahtar + farkli icerikle ikinci duzeltme
            // talebi yazilmadigi halde basarili gorunemez — conflict.
            var uyumsuz = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, orijinalId, duzNo,
                    "baska duzeltme", "duz-3", Simdi.AddDays(1)));
            Assert.Contains("IDEMPOTENCY_CONFLICT", uyumsuz.Message);
            var uyumsuzBelge = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, orijinalId, "DUZ-2099-999998",
                    "Fazla tahsilat duzeltmesi", "duz-4", Simdi.AddDays(1)));
            Assert.Contains("IDEMPOTENCY_CONFLICT", uyumsuzBelge.Message);
            await islem.CommitAsync();
        }

        // Ters satir: acik gune + yarin vardiyasina bagli, DUZ belge no,
        // odeme_turu orijinalin kopyasi (Nakit), yon terslenmis.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var ters = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Id == tersId);
        Assert.Equal(KasaHareketTuru.TersKayit, ters.Turu);
        Assert.Equal(orijinalId, ters.TersKayitId);
        Assert.Equal(yarinVardiya.Id, ters.VardiyaId);
        Assert.Equal(duzNo, ters.BelgeNo);
        Assert.Equal("Nakit", ters.OdemeTuru);
        Assert.Equal(KasaHareketYonu.Cikis, ters.Yon);
        Assert.Equal(KasaHareket.IsGunuTuret(Simdi.AddDays(1)), ters.IsGunu);

        // Orijinal degismedi — append-only.
        var orijinal = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Id == orijinalId);
        Assert.Equal(KasaHareketYonu.Giris, orijinal.Yon);
        Assert.Equal(70m, orijinal.Tutar);
        Assert.Equal(bugun, orijinal.IsGunu);
    }

    [Fact]
    public async Task DuzeltmeKaydiYazAsync_TerslenemezTurVeYetkiKurallari()
    {
        // TersKayit kalibi: tersin tersi ve AcilisDevir/SayimFarki
        // turleri duzeltme yoluyla da terslenemez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube, vardiya) = await GiderSahnesiKurAsync(dize, tenantBaglami);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        Guid orijinalId;
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            orijinalId = await kasaSozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, vardiya.KasaId, vardiya.Id, 10m, "Nakit",
                null, "kasa-satis:t2:1", Simdi);
            var ilk = await kasaSozlesme.DuzeltmeKaydiYazAsync(
                baglanti, islem, isletme.Id, orijinalId, "DUZ-2026-000001",
                "duzeltme", "d1", Simdi);

            // Ters satirin kendisi terslenemez.
            var tersinTersi = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, ilk, "DUZ-2026-000002",
                    "x", "d2", Simdi));
            Assert.Contains("TERS_KAYIT", tersinTersi.Message);

            // Kayitsiz orijinal → KASA_HAREKET_YOK.
            var yok = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, Guid.CreateVersion7(),
                    "DUZ-2026-000003", "x", "d3", Simdi));
            Assert.Contains("KASA_HAREKET_YOK", yok.Message);
            await islem.CommitAsync();
        }

        // AcilisDevir terslenemez — devirli acilmis ikinci kasa uzerinden
        // orijinal AcilisDevir satirini bul.
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var ikinciKasa = await servis.KasaTanimlaAsync(
            isletme.Id, sube.Id, "Yedek Kasa", Simdi);
        await servis.KasaAcisAsync(
            isletme.Id, ikinciKasa.Id, 25m, Guid.CreateVersion7(), "acis-devir", Simdi);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var devir = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.Turu == KasaHareketTuru.AcilisDevir);
        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var ret = await Assert.ThrowsAsync<InvalidOperationException>(
                () => kasaSozlesme.DuzeltmeKaydiYazAsync(
                    baglanti, islem, isletme.Id, devir.Id, "DUZ-2026-000004",
                    "x", "d4", Simdi));
            Assert.Contains("TERS_KAYIT", ret.Message);
            await islem.RollbackAsync();
        }
    }

    private static async Task<(Isletme, Sube, Musteri, Vardiya)> TahsilatSahnesiKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        return (isletme, sube, musteri, vardiya);
    }

    // TBP-145 sahne: isletme + sube + (istege bagli) operasyon ayarlari +
    // kasa + acik vardiya — gider yetki kapisi ayar satirina bakar.
    private static async Task<(Isletme, Sube, Vardiya)> GiderSahnesiKurAsync(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
        bool ayarlariKur = true)
    {
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        if (ayarlariKur)
        {
            await OperasyonAyarlariKurAsync(dize, tenantBaglami, isletme);
        }

        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);
        return (isletme, sube, vardiya);
    }

    private static async Task OperasyonAyarlariKurAsync(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
        Isletme isletme)
    {
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
        await baglam.SaveChangesAsync();
    }

    private static async Task<Musteri> MusteriKurAsync(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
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

    private static MusteriTahsilatSozlesmeUyarlayici TahsilatSozlesmesiOlustur(
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(tenantBaglami, new BelgeNumaraSozlesmeUyarlayici());

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, AccountingMigrationAdimlari.GunSonuOlaySurumu);
        return dize;
    }

    [Fact]
    public async Task KasaBaglamCozAsync_PasifVeyaYanlisSube_KasaUygunsu()
    {
        // Sozlesme §2.5 (TBP-146): sahip yalniz dogrular — pasif kasa
        // ve sube uyumsuzlugu KASA_UYGUNSUZ, kayitsiz kasa KASA_YOK.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var uyumsuz = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.KasaBaglamCozAsync(
                    baglanti, islem, isletme.Id, kasa.Id, Guid.CreateVersion7()));
            Assert.Contains("KASA_UYGUNSUZ", uyumsuz.Message);

            var yok = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.KasaBaglamCozAsync(
                    baglanti, islem, isletme.Id, Guid.CreateVersion7(), sube.Id));
            Assert.Contains("KASA_YOK", yok.Message);
            await islem.RollbackAsync();
        }

        // Kilidi tutan islem kapanmadan baska baglantidan pasiflestirme
        // yapilamaz — once tx birakilir, sonra kasa pasifle cevrilir.
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Attach(kasa);
            kasa.Pasiflestir(Simdi);
            await baglam.SaveChangesAsync();
        }

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            var pasif = await Assert.ThrowsAsync<InvalidOperationException>(
                () => sozlesme.KasaBaglamCozAsync(
                    baglanti, islem, isletme.Id, kasa.Id, sube.Id));
            Assert.Contains("KASA_UYGUNSUZ", pasif.Message);
            await islem.RollbackAsync();
        }
    }

    [Fact]
    public async Task KasaBaglamCozAsync_VardiyasizNullVardiyaliIdDoner()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            Assert.Null(await sozlesme.KasaBaglamCozAsync(
                baglanti, islem, isletme.Id, kasa.Id, sube.Id));
            await islem.RollbackAsync();
        }

        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 0m, Guid.CreateVersion7(), "acis-1", Simdi);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            Assert.Equal(vardiya.Id, await sozlesme.KasaBaglamCozAsync(
                baglanti, islem, isletme.Id, kasa.Id, sube.Id));
            await islem.RollbackAsync();
        }
    }

    [Fact]
    public async Task TersKayitAnahtarlaYazAsync_OrijinalYoksaNullVarVeTekReplay()
    {
        // TBP-146: satis iptali tersi orijinalin anahtar kalibiyla bulur;
        // koprusu hic yazilmamis odeme satiri sessizce atlanir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var islem = await baglanti.BeginTransactionAsync();

        Assert.Null(await sozlesme.TersKayitAnahtarlaYazAsync(
            baglanti, islem, isletme.Id, "kasa-satis:yok:1", "t-yok", Simdi));

        var satisId = Guid.CreateVersion7();
        var orijinalId = await sozlesme.SatisTahsilatYazAsync(
            baglanti, islem, isletme.Id, kasa.Id, null, 80m, "Nakit", "SAT-1",
            $"kasa-satis:{satisId}:1", Simdi);

        var tersId = await sozlesme.TersKayitAnahtarlaYazAsync(
            baglanti, islem, isletme.Id, $"kasa-satis:{satisId}:1",
            $"kasa-satis-ters:{satisId}:1", Simdi);
        Assert.NotNull(tersId);
        Assert.NotEqual(orijinalId, tersId);

        // Ikinci cagri mevcut tersi replay eder — ikinci etki uretmez.
        Assert.Equal(tersId, await sozlesme.TersKayitAnahtarlaYazAsync(
            baglanti, islem, isletme.Id, $"kasa-satis:{satisId}:1",
            $"kasa-satis-ters:{satisId}:1", Simdi));
        await islem.CommitAsync();

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var ters = await oku.KasaHareketler.SingleAsync(h => h.Id == tersId);
        Assert.Equal(KasaHareketTuru.TersKayit, ters.Turu);
        Assert.Equal(KasaHareketYonu.Cikis, ters.Yon);
        Assert.Equal(orijinalId, ters.TersKayitId);
    }

    [Fact]
    public async Task BeklenenKasaAsync_YontemKirilimiVeNetTutar()
    {
        // Sozlesme §2.6 kabul senaryosu (TBP-146): 100 acilis + 30 nakit
        // satis - 20 gider = 110 beklenen fiziksel nakit; 70 kart + 50
        // banka beklenen disinda ayri kirilim. Vardiyasiz SatisTahsilat
        // istisnasi da ayni gun kovasina dahildir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi);
        var sozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await sozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 30m, "Nakit", "SAT-1", "s-1", Simdi);
            await sozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, null, 70m, "Kart", "SAT-2", "s-2", Simdi);
            await sozlesme.SatisTahsilatYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, null, 50m, "Banka", "SAT-3", "s-3", Simdi);
            await sozlesme.GiderOdemeYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, vardiya.Id, 20m, null, "kira", "g-1", Simdi);
            await islem.CommitAsync();
        }

        var gunSonu = new GunSonuSozlesmeUyarlayici();
        await using var oku = new NpgsqlConnection(dize);
        await oku.OpenAsync();
        var ozet = await gunSonu.BeklenenKasaAsync(
            oku, null, isletme.Id, kasa.Id, KasaHareket.IsGunuTuret(Simdi));

        Assert.Equal(110m, ozet.BeklenenNakit);
        Assert.Equal(70m, ozet.KartToplami);
        Assert.Equal(50m, ozet.BankaToplami);

        // Baska gun veya baska kasa icin ayni ozet sifirdir.
        var baska = await gunSonu.BeklenenKasaAsync(
            oku, null, isletme.Id, kasa.Id,
            KasaHareket.IsGunuTuret(Simdi).AddDays(1));
        Assert.Equal(0m, baska.BeklenenNakit);
    }

    private static async Task<(Isletme Isletme, Sube Sube)> IsletmeVeSubeKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            await baglam.SaveChangesAsync();
        }

        return (isletme, sube);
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
