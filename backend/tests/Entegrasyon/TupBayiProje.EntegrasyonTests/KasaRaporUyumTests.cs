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

// TBP-149 / SOT-ACC-002 §2.8: denetim_iz append-only iz, kasa-gun ve
// cari bakiye projection'larinin trigger beslemesi, deger-denetimli
// dogrudan-yazim guard'lari ve rebuild determinizmi (StokUyumTests
// kalibi). Projection authoritative degildir; drift sessizce
// duzeltilemez — her calisma rapor_uyum'a iz birakir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class KasaRaporUyumTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 29, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_RaporProjectionSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.RaporProjectionSurumu);

        Assert.True(await TabloVarMiAsync(dize, "denetim_iz"));
        Assert.True(await TabloVarMiAsync(dize, "rapor_kasa_gun"));
        Assert.True(await TabloVarMiAsync(dize, "rapor_cari_bakiye"));
        Assert.True(await TabloVarMiAsync(dize, "rapor_uyum"));
        // TenantOps 9 + Customers 4 + Pricing 1 + Accounting 10.
        Assert.Equal(24, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task RaporKasaGun_HareketVeGunSonuTriggerlari_SenaryoKiriliminiYansitir()
    {
        // §2.6 kabul senaryosu uzerinden projection karsiligi: 100
        // acilis + 30 nakit + 70 kart + 50 banka - 20 nakit gider,
        // sayim 110 → fark 0, Kapali.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satir = await oku.RaporKasaGunler.AsNoTracking()
            .SingleAsync(r => r.KasaId == sahne.KasaId);

        Assert.Equal(sahne.IsGunu, satir.IsGunu);
        Assert.Equal(130m, satir.NakitGiris);
        Assert.Equal(20m, satir.NakitCikis);
        Assert.Equal(70m, satir.KartToplam);
        Assert.Equal(50m, satir.BankaToplam);
        Assert.Equal(0m, satir.SayimFarki);
        Assert.Equal(5, satir.SatirSayisi);
        Assert.Equal("Kapali", satir.GunDurum);
        Assert.Equal(110m, satir.SayilanTutar);
        Assert.Equal(110m, satir.BeklenenTutar);
        Assert.Equal(0m, satir.Fark);
    }

    [Fact]
    public async Task DenetimIz_KaynakYazimVeGuncelleme_IzUretirVeAppendOnlyKalir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);

        // kasa_hareket: 5 satir Eklendi; gun_sonu: 1 Eklendi + Kapali'ya
        // geciste Guncellendi.
        Assert.Equal(5, await KayitSayisiAsync(dize,
            "tup.denetim_iz WHERE kaynak_tablo = 'kasa_hareket' AND islem = 'Eklendi'"));
        Assert.Equal(1, await KayitSayisiAsync(dize,
            "tup.denetim_iz WHERE kaynak_tablo = 'gun_sonu' AND islem = 'Eklendi'"));
        Assert.Equal(1, await KayitSayisiAsync(dize,
            "tup.denetim_iz WHERE kaynak_tablo = 'gun_sonu' AND islem = 'Guncellendi'"));

        // Iz kaynak satira izlenebilir.
        var izKasa = await TekDegerSorAsync(dize,
            "SELECT kaynak_id::text FROM tup.denetim_iz " +
            "WHERE kaynak_tablo = 'kasa_hareket' AND islem = 'Eklendi' " +
            "AND ozet->>'idempotency_key' = 'kasa-satis:s1:1'");
        Assert.NotNull(izKasa);

        // Append-only: UPDATE/DELETE reddedilir.
        foreach (var sql in new[]
        {
            "UPDATE tup.denetim_iz SET ozet = '{}'::jsonb WHERE kaynak_tablo = 'kasa_hareket'",
            "DELETE FROM tup.denetim_iz WHERE kaynak_tablo = 'gun_sonu'",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("P0001", hata.SqlState);
        }
    }

    [Fact]
    public async Task RaporCariBakiye_CariHareketTriggeri_BorcAlacakToplar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now()), " +
            $"('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Alacak', 120, 'a-1', now())");

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satir = await oku.RaporCariBakiyeler.AsNoTracking()
            .SingleAsync(r => r.MusteriId == musteri.Id);

        Assert.Equal(300m, satir.BorcToplam);
        Assert.Equal(120m, satir.AlacakToplam);
        Assert.Equal(2, satir.SatirSayisi);

        // cari_hareket yazimi denetim izine de duser.
        Assert.Equal(2, await KayitSayisiAsync(dize,
            "tup.denetim_iz WHERE kaynak_tablo = 'cari_hareket' AND islem = 'Eklendi'"));
    }

    [Fact]
    public async Task Kisit_DogrudanRaporYazimi_TutarsizDegerleReddedilir()
    {
        // Guard'lar flag degil deger denetimidir: ledger'dan turetilmis
        // degerle birebir ayni olmayan yazim ve anahtar tasiymasi
        // reddedilir; set_config ile bypass uretmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now())");

        foreach (var sql in new[]
        {
            $"UPDATE tup.rapor_kasa_gun SET nakit_giris = 0 WHERE kasa_id = '{sahne.KasaId}'",
            "SELECT set_config('tup.rebuild_izni','1',true); " +
            $"UPDATE tup.rapor_kasa_gun SET kart_toplam = 999 WHERE kasa_id = '{sahne.KasaId}'",
            // Anahtar tasiymasi eski kovayi sessizce dusururdu.
            $"UPDATE tup.rapor_kasa_gun SET is_gunu = is_gunu + 1 WHERE kasa_id = '{sahne.KasaId}'",
            // Kaynak satir varken DELETE reddedilir.
            $"DELETE FROM tup.rapor_kasa_gun WHERE kasa_id = '{sahne.KasaId}'",
            $"UPDATE tup.rapor_cari_bakiye SET borc_toplam = 999 WHERE musteri_id = '{musteri.Id}'",
            $"DELETE FROM tup.rapor_cari_bakiye WHERE musteri_id = '{musteri.Id}'",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("P0001", hata.SqlState);
        }
    }

    [Fact]
    public async Task Uyum_DriftsizLedgerlaUyumlu_KayitYazarDriftYok()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now())");

        var uyumlastirici = new KasaCariRaporUyumlastirici(BaglamOlustur(dize, tenantBaglami));
        var kasaGun = await uyumlastirici.UyumlaAsync(
            sahne.Isletme.Id, RaporUyum.KaynakKasaGun, onar: true);
        var cari = await uyumlastirici.UyumlaAsync(
            sahne.Isletme.Id, RaporUyum.KaynakCariBakiye, onar: true);

        Assert.False(kasaGun.DriftVar);
        Assert.Empty(kasaGun.Farklar);
        Assert.False(kasaGun.Onarildi);
        Assert.False(cari.DriftVar);
        Assert.Empty(cari.Farklar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var uyumlar = await oku.RaporUyumlar.ToListAsync();
        Assert.Equal(2, uyumlar.Count);
        Assert.All(uyumlar, u =>
        {
            Assert.False(u.DriftVar);
            Assert.Equal(0, u.KalemSayisi);
            Assert.Equal("drift yok", u.Detay);
        });
        Assert.Contains(uyumlar, u => u.Kaynak == RaporUyum.KaynakKasaGun);
        Assert.Contains(uyumlar, u => u.Kaynak == RaporUyum.KaynakCariBakiye);
    }

    [Fact]
    public async Task Uyum_DriftiTespitEder_OnarimRebuildIleDuzeltir()
    {
        // Drift senaryosu: rapor_kasa_gun'da bozulan toplam + izsiz
        // hayalet gun satiri; rapor_cari_bakiye'de bozulan toplam +
        // hareketsiz musterinin hayalet satiri (guard gecici kapatilir
        // — deger denetimi drift'li yazima izin vermez).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme);
        var hayaletMusteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme, "Hayalet Ltd");
        var hayaletGun = sahne.IsGunu.AddDays(1);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now())");
        await KomutCalistirAsync(dize,
            "ALTER TABLE tup.rapor_kasa_gun DISABLE TRIGGER trg_rkg_dogrudan; " +
            $"UPDATE tup.rapor_kasa_gun SET nakit_giris = 999 WHERE kasa_id = '{sahne.KasaId}'; " +
            "INSERT INTO tup.rapor_kasa_gun (isletme_id, kasa_id, is_gunu, nakit_giris, nakit_cikis, " +
            $"kart_toplam, banka_toplam, sayim_farki, satir_sayisi, guncelleme_zamani) VALUES " +
            $"('{sahne.Isletme.Id}', '{sahne.KasaId}', '{hayaletGun:yyyy-MM-dd}', 0, 0, 0, 0, 0, 0, now()); " +
            "ALTER TABLE tup.rapor_kasa_gun ENABLE TRIGGER trg_rkg_dogrudan; " +
            "ALTER TABLE tup.rapor_cari_bakiye DISABLE TRIGGER trg_rcb_dogrudan; " +
            $"UPDATE tup.rapor_cari_bakiye SET borc_toplam = 999 WHERE musteri_id = '{musteri.Id}'; " +
            "INSERT INTO tup.rapor_cari_bakiye (isletme_id, musteri_id, borc_toplam, alacak_toplam, " +
            $"satir_sayisi, son_kayit_zamani) VALUES ('{sahne.Isletme.Id}', '{hayaletMusteri.Id}', 0, 0, 0, now()); " +
            "ALTER TABLE tup.rapor_cari_bakiye ENABLE TRIGGER trg_rcb_dogrudan");

        var uyumlastirici = new KasaCariRaporUyumlastirici(BaglamOlustur(dize, tenantBaglami));
        var kasaGun = await uyumlastirici.UyumlaAsync(sahne.Isletme.Id, RaporUyum.KaynakKasaGun, onar: true);
        var cari = await uyumlastirici.UyumlaAsync(sahne.Isletme.Id, RaporUyum.KaynakCariBakiye, onar: true);

        Assert.True(kasaGun.DriftVar);
        Assert.True(kasaGun.Onarildi);
        Assert.Equal(2, kasaGun.Farklar.Count);
        Assert.Contains(kasaGun.Farklar, f => f.Alan == "nakit_giris");
        Assert.Contains(kasaGun.Farklar, f => f.Alan == "satir" && f.ProjectionDegeri == "var");
        Assert.True(cari.DriftVar);
        Assert.True(cari.Onarildi);
        Assert.Equal(2, cari.Farklar.Count);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var uyumlar = await oku.RaporUyumlar.ToListAsync();
        Assert.Equal(2, uyumlar.Count);
        Assert.All(uyumlar, u => Assert.True(u.DriftVar && u.Onarildi));

        // Rebuild sonrasi projection ledger'la esit; hayaletler silindi.
        var kg = await oku.RaporKasaGunler.AsNoTracking()
            .SingleAsync(r => r.KasaId == sahne.KasaId && r.IsGunu == sahne.IsGunu);
        Assert.Equal(130m, kg.NakitGiris);
        Assert.DoesNotContain(await oku.RaporKasaGunler.ToListAsync(),
            r => r.IsGunu == hayaletGun);
        var cb = await oku.RaporCariBakiyeler.AsNoTracking()
            .SingleAsync(r => r.MusteriId == musteri.Id);
        Assert.Equal(300m, cb.BorcToplam);
        Assert.DoesNotContain(await oku.RaporCariBakiyeler.ToListAsync(),
            r => r.MusteriId == hayaletMusteri.Id);
    }

    [Fact]
    public async Task Uyum_TespitOnarmazsaProjectionDegismez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, _) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);
        var isletmeId = isletme.Id;
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now())");
        await KomutCalistirAsync(dize,
            "ALTER TABLE tup.rapor_cari_bakiye DISABLE TRIGGER trg_rcb_dogrudan; " +
            $"UPDATE tup.rapor_cari_bakiye SET borc_toplam = 999 WHERE musteri_id = '{musteri.Id}'; " +
            "ALTER TABLE tup.rapor_cari_bakiye ENABLE TRIGGER trg_rcb_dogrudan");

        var sonuc = await new KasaCariRaporUyumlastirici(BaglamOlustur(dize, tenantBaglami))
            .UyumlaAsync(isletmeId, RaporUyum.KaynakCariBakiye, onar: false);

        Assert.True(sonuc.DriftVar);
        Assert.False(sonuc.Onarildi);
        Assert.Single(sonuc.Farklar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        // Tespit modunda projection'a dokunulmaz.
        Assert.Equal(999m, (await oku.RaporCariBakiyeler.AsNoTracking()
            .SingleAsync(r => r.MusteriId == musteri.Id)).BorcToplam);
        var uyum = Assert.Single(await oku.RaporUyumlar.ToListAsync());
        Assert.True(uyum.DriftVar);
        Assert.False(uyum.Onarildi);
    }

    [Fact]
    public async Task Rebuild_AyniLedgerdanAyniProjectionIkiKezUretir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{musteri.IsletmeId}', '{musteri.Id}', 'Borc', 300, 'b-1', now())");

        var ilkGoruntu = await RaporGoruntusuAsync(dize, sahne.Isletme.Id);

        await KomutCalistirAsync(dize,
            $"SELECT tup.rapor_kasa_gun_rebuild('{sahne.Isletme.Id}'); " +
            $"SELECT tup.rapor_cari_bakiye_rebuild('{sahne.Isletme.Id}')");
        var ikinciGoruntu = await RaporGoruntusuAsync(dize, sahne.Isletme.Id);

        await KomutCalistirAsync(dize,
            $"SELECT tup.rapor_kasa_gun_rebuild('{sahne.Isletme.Id}'); " +
            $"SELECT tup.rapor_cari_bakiye_rebuild('{sahne.Isletme.Id}')");
        var ucuncuGoruntu = await RaporGoruntusuAsync(dize, sahne.Isletme.Id);

        // Ayni ledger'dan ayni projection: tum degerler VE zaman
        // damgasi dahil (now() turetilmez).
        Assert.Equal(ilkGoruntu, ikinciGoruntu);
        Assert.Equal(ikinciGoruntu, ucuncuGoruntu);
    }

    [Fact]
    public async Task Rebuild_HareketsizGunSonu_SatiriVeSnapshotKorur()
    {
        // Codex P1 regresyonu: gun_sonu kaydi olup kasa_hareket'i
        // olmayan gun rebuild'de dusmez ve snapshot'i korunur.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        await OperasyonAyarlariKurAsync(dize, tenantBaglami, isletme);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var hareketsizGun = KasaHareket.IsGunuTuret(Simdi).AddDays(1);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var sayimYapan = Guid.CreateVersion7();

        await using (var baglanti = new NpgsqlConnection(dize))
        {
            await baglanti.OpenAsync();
            await using var islem = await baglanti.BeginTransactionAsync();
            await gunSonu.SayimYazAsync(
                baglanti, islem, isletme.Id, kasa.Id, hareketsizGun, 0m, sayimYapan);
            await gunSonu.GunKapatAsync(
                baglanti, islem, isletme.Id, kasa.Id, hareketsizGun, sayimYapan);
            await islem.CommitAsync();
        }

        await KomutCalistirAsync(dize,
            $"SELECT tup.rapor_kasa_gun_rebuild('{isletme.Id}')");

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satir = await oku.RaporKasaGunler.AsNoTracking()
            .SingleAsync(r => r.KasaId == kasa.Id && r.IsGunu == hareketsizGun);
        Assert.Equal(0m, satir.NakitGiris);
        Assert.Equal(0, satir.SatirSayisi);
        Assert.Equal("Kapali", satir.GunDurum);
        Assert.Equal(0m, satir.SayilanTutar);
    }

    [Fact]
    public async Task UygulaAsync_TarihselKayitli_MigrationBackfillDoldurur()
    {
        // Codex tur-3 P1: kaynak tablolar onceki surumlerden geldigi icin
        // mevcut tenant'ta tarihsel satirlar bulunur; trigger'lar yalniz
        // sonraki yazimlari beslediginden migration'in sonundaki rebuild
        // backfill'i projection'i aninda doldurmali.
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        // Projection trigger'lari henuz kurulmamis surume kadar uygula.
        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KapaliDonemKilidiSurumu);

        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var sahne = await KasaSahnesiKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, sahne.Isletme);
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.cari_hareket (id, isletme_id, musteri_id, turu, tutar, idempotency_key, kayit_zamani) " +
            $"VALUES (uuidv7(), '{sahne.Isletme.Id}', '{musteri.Id}', 'Borc', 250, 'cari-bf-1', now())");

        // Kademeli devam: RaporProjectionSurumu tarihsel veriyi backfill etmeli.
        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.RaporProjectionSurumu);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kasaSatir = await oku.RaporKasaGunler.AsNoTracking()
            .SingleAsync(r => r.KasaId == sahne.KasaId);
        Assert.Equal(130m, kasaSatir.NakitGiris);
        Assert.Equal(20m, kasaSatir.NakitCikis);
        Assert.Equal(70m, kasaSatir.KartToplam);
        Assert.Equal(50m, kasaSatir.BankaToplam);
        Assert.Equal("Kapali", kasaSatir.GunDurum);
        Assert.Equal(110m, kasaSatir.SayilanTutar);

        var cariSatir = await oku.RaporCariBakiyeler.AsNoTracking()
            .SingleAsync(r => r.MusteriId == musteri.Id);
        Assert.Equal(250m, cariSatir.BorcToplam);
        Assert.Equal(0m, cariSatir.AlacakToplam);
        Assert.Equal(1, cariSatir.SatirSayisi);
    }

    [Fact]
    public async Task Uyum_GecersizKaynak_ArgumentHatasiVerir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var hata = await Assert.ThrowsAsync<ArgumentException>(() =>
            new KasaCariRaporUyumlastirici(BaglamOlustur(dize, tenantBaglami))
                .UyumlaAsync(Guid.CreateVersion7(), "baska_kaynak", onar: true));
        Assert.Equal("kaynak", hata.ParamName);
    }

    // 100 acilis + 30 nakit + 70 kart + 50 banka - 20 gider; sayim 110
    // → fark 0 ve Kapali. Donus: kasa/gun anahtari.
    private static async Task<(Isletme Isletme, Guid KasaId, DateOnly IsGunu)> KasaSahnesiKurAsync(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var (isletme, sube) = await IsletmeVeSubeKurAsync(dize, tenantBaglami);
        await OperasyonAyarlariKurAsync(dize, tenantBaglami, isletme);
        var servis = new KasaServisi(BaglamOlustur(dize, tenantBaglami));
        var kasa = await servis.KasaTanimlaAsync(isletme.Id, sube.Id, "Ana Kasa", Simdi);
        var vardiya = await servis.KasaAcisAsync(
            isletme.Id, kasa.Id, 100m, Guid.CreateVersion7(), "acis-1", Simdi);
        var kasaSozlesme = new KasaHareketSozlesmeUyarlayici(tenantBaglami);
        var gunSonu = new GunSonuSozlesmeUyarlayici();
        var isGunu = KasaHareket.IsGunuTuret(Simdi);
        var sayimYapan = Guid.CreateVersion7();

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
            await gunSonu.SayimYazAsync(baglanti, islem, isletme.Id, kasa.Id, isGunu, 110m, sayimYapan);
            await gunSonu.GunKapatAsync(baglanti, islem, isletme.Id, kasa.Id, isGunu, sayimYapan);
            await islem.CommitAsync();
        }

        return (isletme, kasa.Id, isGunu);
    }

    private static async Task<string> RaporGoruntusuAsync(string dize, Guid isletmeId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT string_agg(satir, E'\\n' ORDER BY satir) FROM ( " +
            "SELECT 'kg:' || kasa_id || ':' || is_gunu || ':' || nakit_giris || ':' || " +
            "nakit_cikis || ':' || kart_toplam || ':' || banka_toplam || ':' || sayim_farki || ':' || " +
            "satir_sayisi || ':' || COALESCE(gun_durum,'-') || ':' || COALESCE(sayilan_tutar::text,'-') || ':' || " +
            "COALESCE(beklenen_tutar::text,'-') || ':' || COALESCE(fark::text,'-') || ':' || " +
            "guncelleme_zamani AS satir FROM tup.rapor_kasa_gun WHERE isletme_id = @i " +
            "UNION ALL " +
            "SELECT 'cb:' || musteri_id || ':' || borc_toplam || ':' || alacak_toplam || ':' || " +
            "satir_sayisi || ':' || son_kayit_zamani FROM tup.rapor_cari_bakiye WHERE isletme_id = @i) t",
            baglanti);
        komut.Parameters.AddWithValue("@i", isletmeId);
        return (string)(await komut.ExecuteScalarAsync())!;
    }

    private static async Task<(Isletme Isletme, Sube Sube)> IsletmeVeSubeKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Isletmeler.Add(isletme);
        baglam.Subeler.Add(sube);
        await baglam.SaveChangesAsync();
        return (isletme, sube);
    }

    private static async Task<Musteri> MusteriKurAsync(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
        Isletme isletme,
        string ad = "Kara Market")
    {
        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, ad, null, null, Simdi);
        await using var musteriBaglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        musteriBaglam.Musteriler.Add(musteri);
        await musteriBaglam.SaveChangesAsync();
        return musteri;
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

    private static AccountingTenantVeritabaniBaglami BaglamOlustur(
        string dize,
        TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(
            new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, AccountingMigrationAdimlari.RaporProjectionSurumu);
        return dize;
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
        return (await komut.ExecuteScalarAsync())?.ToString() ?? string.Empty;
    }

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
