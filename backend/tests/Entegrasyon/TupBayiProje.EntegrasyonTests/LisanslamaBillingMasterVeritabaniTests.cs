using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Billing.Domain;
using TupBayiProje.Moduller.Licensing.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-167: Licensing + Billing master semasi gercek PostgreSQL'de dogrulanir —
// tablo/kolon/kisit/indeks goruntusu pg_catalog'dan okunur; CHECK durum kumesi,
// UNIQUE dedup ve Restrict FK davranisi dogrudan DB hatasiyla kanitlanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class LisanslamaBillingMasterVeritabaniTests
{
    private readonly PostgreSqlKonteyneri postgreSql;

    public LisanslamaBillingMasterVeritabaniTests(PostgreSqlKonteyneri postgreSql) =>
        this.postgreSql = postgreSql;

    private static readonly DateTimeOffset Simdi = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private static readonly string[] BeklenenNesneler =
    [
        "i:ak_lisans_tenant_id",
        "i:ix_abonelik_durum",
        "i:ix_abonelik_tenant_id",
        "i:ix_cihaz_durum",
        "i:ix_cihaz_lisans_id",
        "i:ix_cihaz_tenant_id_lisans_id",
        "i:ix_lisans_durum",
        "i:ix_odeme_denemesi_niyet_id",
        "i:ix_odeme_denemesi_saglayici_deneme_id",
        "i:ix_odeme_niyeti_abonelik_id",
        "i:ix_odeme_niyeti_durum",
        "i:ix_odeme_saglayici_olayi_niyet_id",
        "i:pk_abonelik",
        "i:pk_cihaz",
        "i:pk_lisans",
        "i:pk_odeme_denemesi",
        "i:pk_odeme_niyeti",
        "i:pk_odeme_saglayici_olayi",
        "i:ux_lisans_abonelik_id",
        "i:ux_odeme_niyeti_idempotency_key",
        "i:ux_odeme_saglayici_olayi_olay_id",
        "r:abonelik",
        "r:cihaz",
        "r:lisans",
        "r:odeme_denemesi",
        "r:odeme_niyeti",
        "r:odeme_saglayici_olayi",
    ];

    private static readonly string[] BeklenenKolonlar =
    [
        "abonelik.cihaz_limiti:integer:notnull:varsayilan-yok:uretim-yok",
        "abonelik.donem_bitis_zamani:timestamp with time zone:null:varsayilan-yok:uretim-yok",
        "abonelik.donem_suresi_gun:integer:notnull:varsayilan-yok:uretim-yok",
        "abonelik.durum:character varying(32):notnull:varsayilan-yok:uretim-yok",
        "abonelik.grace_bitis_zamani:timestamp with time zone:null:varsayilan-yok:uretim-yok",
        "abonelik.grace_suresi_gun:integer:notnull:varsayilan-yok:uretim-yok",
        "abonelik.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "abonelik.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "abonelik.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "abonelik.son_odeme_niyeti_id:uuid:null:varsayilan-yok:uretim-yok",
        "abonelik.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "abonelik.trial_bitis_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "abonelik.trial_suresi_gun:integer:notnull:varsayilan-yok:uretim-yok",
        "cihaz.ad:character varying(128):notnull:varsayilan-yok:uretim-yok",
        "cihaz.aktivasyon_zamani:timestamp with time zone:null:varsayilan-yok:uretim-yok",
        "cihaz.durum:character varying(32):notnull:varsayilan-yok:uretim-yok",
        "cihaz.geri_alma_zamani:timestamp with time zone:null:varsayilan-yok:uretim-yok",
        "cihaz.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "cihaz.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "cihaz.lisans_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "cihaz.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "cihaz.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "lisans.abonelik_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "lisans.durum:character varying(32):notnull:varsayilan-yok:uretim-yok",
        "lisans.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "lisans.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "lisans.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "lisans.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_denemesi.baslangic_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "odeme_denemesi.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_denemesi.odeme_niyeti_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_denemesi.saglayici_deneme_id:character varying(256):null:varsayilan-yok:uretim-yok",
        "odeme_denemesi.sonuc_kodu:character varying(128):null:varsayilan-yok:uretim-yok",
        "odeme_denemesi.sonuc_zamani:timestamp with time zone:null:varsayilan-yok:uretim-yok",
        "odeme_niyeti.abonelik_id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.deneme_sayisi:integer:notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.durum:character varying(32):notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.idempotency_key:character varying(256):notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.para_birimi:character varying(3):notnull:varsayilan-yok:uretim-yok",
        "odeme_niyeti.tutar:numeric(19,4):notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.alinma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.isleme_durumu:character varying(32):notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.niyet_beyani:uuid:null:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.odeme_niyeti_id:uuid:null:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.olay_tipi:character varying(128):notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.saglayici_deneme_id:character varying(256):null:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.saglayici_olay_id:character varying(256):notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.saglayici_olay_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
        "odeme_saglayici_olayi.sonuc:character varying(32):notnull:varsayilan-yok:uretim-yok",
    ];

    private static readonly string[] BeklenenKisitlar =
    [
        "abonelik.ck_abonelik_durum",
        "abonelik.ck_abonelik_plan",
        "abonelik.pk_abonelik",
        "cihaz.ck_cihaz_aktivasyon",
        "cihaz.ck_cihaz_durum",
        "cihaz.ck_cihaz_geri_alma",
        "cihaz.fk_cihaz_lisans",
        "cihaz.pk_cihaz",
        "lisans.ak_lisans_tenant_id",
        "lisans.ck_lisans_durum",
        "lisans.fk_lisans_abonelik",
        "lisans.pk_lisans",
        "odeme_denemesi.ck_odeme_denemesi_sonuc",
        "odeme_denemesi.fk_odeme_denemesi_niyet",
        "odeme_denemesi.pk_odeme_denemesi",
        "odeme_niyeti.ck_odeme_niyeti_durum",
        "odeme_niyeti.ck_odeme_niyeti_para_birimi",
        "odeme_niyeti.ck_odeme_niyeti_tutar",
        "odeme_niyeti.pk_odeme_niyeti",
        "odeme_saglayici_olayi.ck_odeme_saglayici_olayi_isleme",
        "odeme_saglayici_olayi.ck_odeme_saglayici_olayi_sonuc",
        "odeme_saglayici_olayi.fk_odeme_saglayici_olayi_niyet",
        "odeme_saglayici_olayi.pk_odeme_saglayici_olayi",
    ];

    private const string NesneSorgusu = """
        SELECT c.relkind::text || ':' || c.relname
        FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relname NOT LIKE '%EFMigrationsHistory'
        ORDER BY 1
        """;

    private const string KolonSorgusu = """
        SELECT c.relname || '.' || a.attname || ':' || pg_catalog.format_type(a.atttypid, a.atttypmod)
            || ':' || CASE WHEN a.attnotnull THEN 'notnull' ELSE 'null' END
            || ':' || CASE WHEN a.atthasdef THEN 'varsayilan-var' ELSE 'varsayilan-yok' END
            || ':' || CASE WHEN a.attidentity = '' AND a.attgenerated = '' THEN 'uretim-yok' ELSE 'uretim-var' END
        FROM pg_catalog.pg_attribute a
        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relkind = 'r' AND c.relname NOT LIKE '%EFMigrationsHistory'
            AND a.attnum > 0 AND NOT a.attisdropped
        ORDER BY 1
        """;

    private const string KisitSorgusu = """
        SELECT c.relname || '.' || con.conname
        FROM pg_catalog.pg_constraint con
        JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relname NOT LIKE '%EFMigrationsHistory' AND con.contype <> 'n'
        ORDER BY 1
        """;

    [Fact]
    public async Task Migrationlar_IkiBaglamAyniVeritabaninda_MasterSemasiniKurar()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();

        await using (var lisanslama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            await lisanslama.Database.MigrateAsync();
            Assert.Equal(["20261220220141_LicensingIlkSema"], await lisanslama.Database.GetAppliedMigrationsAsync());
        }

        await using (var billing = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            await billing.Database.MigrateAsync();
            Assert.Equal(
                [
                    "20261220221606_BillingIlkSema",
                    "20261221131830_BillingSaglayiciDenemeIndeksi",
                    "20261221141948_BillingOlayDenemeReferansi",
                    "20261221143340_BillingOlayNiyetBeyani",
                ],
                await billing.Database.GetAppliedMigrationsAsync());
        }

        Assert.Equal(BeklenenNesneler, await SatirlariOkuAsync(baglantiDizesi, NesneSorgusu));
        Assert.Equal(BeklenenKolonlar, await SatirlariOkuAsync(baglantiDizesi, KolonSorgusu));
        Assert.Equal(BeklenenKisitlar, await SatirlariOkuAsync(baglantiDizesi, KisitSorgusu));

        // Gecmis tablolari modul basina ayridir ve master semasinda kalir.
        Assert.Equal(
            ["20261220220141_LicensingIlkSema"],
            await SatirlariOkuAsync(baglantiDizesi, "SELECT \"MigrationId\" FROM master.\"__LicensingEFMigrationsHistory\""));
        Assert.Equal(
            [
                "20261220221606_BillingIlkSema",
                "20261221131830_BillingSaglayiciDenemeIndeksi",
                "20261221141948_BillingOlayDenemeReferansi",
                "20261221143340_BillingOlayNiyetBeyani",
            ],
            await SatirlariOkuAsync(baglantiDizesi, "SELECT \"MigrationId\" FROM master.\"__BillingEFMigrationsHistory\""));
    }

    [Fact]
    public async Task Dongu_AbonelikLisansCihazNiyetDenemeOlay_TekVeritabanindaCalisir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi);
            var lisans = Lisans.Olustur(abonelik, Simdi);
            var cihaz = Cihaz.Kaydet(lisans, "kasa-1", Simdi);
            baglam.AddRange(abonelik, lisans, cihaz);
            await baglam.SaveChangesAsync();

            abonelik.OdemeIleAktiflestir(Guid.CreateVersion7(), Simdi.AddDays(30), Simdi);
            lisans.Aktiflestir(Simdi);
            cihaz.Aktiflestir(Simdi);
            await baglam.SaveChangesAsync();
        }

        Assert.Equal(
            ["Aktif:Aktif:Aktif"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                """
                SELECT a.durum || ':' || l.durum || ':' || c.durum
                FROM master.abonelik a
                JOIN master.lisans l ON l.abonelik_id = a.id
                JOIN master.cihaz c ON c.lisans_id = l.id
                """));

        await using (var baglam = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            var abonelikId = (await SatirlariOkuAsync(baglantiDizesi, "SELECT id::text FROM master.abonelik")).Single();
            var niyet = OdemeNiyeti.Baslat(Guid.Parse(abonelikId), 499.90m, "TRY", "abonelik-1", Simdi);
            baglam.Add(niyet);
            await baglam.SaveChangesAsync();

            niyet.DenemeyeGonder(Simdi);
            var deneme = OdemeDenemesi.Baslat(niyet.Id, "prov-1", Simdi);
            deneme.Sonuclandir("SUCCESS", Simdi.AddMinutes(1));
            var olay = OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
                new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
                    new DogrulanmisSaglayiciOlayVerisi(
                        niyet.Id, "evt_1", "payment.succeeded", Simdi, OdemeOlaySonucu.Basari)),
                Simdi)!;
            niyet.BasariliYap(olay, Simdi.AddMinutes(1));
            baglam.AddRange(deneme, olay);
            await baglam.SaveChangesAsync();
        }

        Assert.Equal(
            ["Basarili:1"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                "SELECT durum || ':' || deneme_sayisi FROM master.odeme_niyeti"));

        // Tuketim isareti kalici: olay state'e uygulandi kaniti olarak Islendi.
        Assert.Equal(
            ["Islendi"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                "SELECT isleme_durumu FROM master.odeme_saglayici_olayi WHERE saglayici_olay_id = 'evt_1'"));
    }

    [Fact]
    public async Task DurumCheckleri_KapaliKumeDisiDegeriReddeder()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();

        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            baglam.Add(Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi));
            await baglam.SaveChangesAsync();
        }

        // Kapali kume disindaki durum CHECK tarafindan reddedilir.
        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi,
            "UPDATE master.abonelik SET durum = 'Donduruldu'");
        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal("ck_abonelik_durum", hata.ConstraintName);

        var niyetHatasi = await SqlHatasiBekleAsync(
            baglantiDizesi,
            $"INSERT INTO master.odeme_niyeti (id, abonelik_id, tutar, para_birimi, idempotency_key, durum, deneme_sayisi, olusturma_zamani, guncelleme_zamani) "
            + $"VALUES (gen_random_uuid(), '{Guid.CreateVersion7()}', 10, 'TRY', 'k-x', 'Bilinmiyor', 0, now(), now())");
        Assert.Equal(PostgresErrorCodes.CheckViolation, niyetHatasi.SqlState);
        Assert.Equal("ck_odeme_niyeti_durum", niyetHatasi.ConstraintName);
    }

    [Fact]
    public async Task DedupVeFkSinirlari_UniqueVeRestrictIleZorlanir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        var abonelikId = Guid.CreateVersion7();
        var niyetId = Guid.CreateVersion7();

        await using (var lisanslama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            var abonelik = Abonelik.Baslat(tenantId, 14, 30, 7, 3, Simdi);
            abonelikId = abonelik.Id;
            lisanslama.Add(abonelik);
            await lisanslama.SaveChangesAsync();
        }

        await using (var billing = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            var niyet = OdemeNiyeti.Baslat(abonelikId, 10m, "TRY", "anahtar-1", Simdi);
            niyetId = niyet.Id;
            billing.Add(niyet);
            await billing.SaveChangesAsync();
        }

        // Ayni idempotency key ikinci niyet tasiyamaz (atomik claim).
        await using (var billing = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            billing.Add(OdemeNiyeti.Baslat(abonelikId, 20m, "TRY", "anahtar-1", Simdi));
            var hata = await Assert.ThrowsAsync<DbUpdateException>(() => billing.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)hata.InnerException!).SqlState);
            Assert.Equal("ux_odeme_niyeti_idempotency_key", ((PostgresException)hata.InnerException!).ConstraintName);
        }

        // Ayni saglayici olay ikinci kez kaydedilemez (INV-PAY-002 dedup).
        await using (var billing = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            billing.Add(DogrulanmisOlay(niyetId, "evt_dedup"));
            await billing.SaveChangesAsync();

            billing.Add(DogrulanmisOlay(niyetId, "evt_dedup"));
            var hata = await Assert.ThrowsAsync<DbUpdateException>(() => billing.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, ((PostgresException)hata.InnerException!).SqlState);
            Assert.Equal("ux_odeme_saglayici_olayi_olay_id", ((PostgresException)hata.InnerException!).ConstraintName);
        }

        // Lisans abonelik olmadan eklenemez; abonelik lisans varken silinemez (Restrict).
        await using (var lisanslama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            var hayaliAbonelik = Abonelik.Baslat(Guid.CreateVersion7(), 14, 30, 7, 3, Simdi);
            lisanslama.Add(Lisans.Olustur(hayaliAbonelik, Simdi));
            var hata = await Assert.ThrowsAsync<DbUpdateException>(() => lisanslama.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, ((PostgresException)hata.InnerException!).SqlState);
            Assert.Equal("fk_lisans_abonelik", ((PostgresException)hata.InnerException!).ConstraintName);
        }

        await using (var lisanslama = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            var abonelik = await lisanslama.FindAsync<Abonelik>(abonelikId);
            lisanslama.Add(Lisans.Olustur(abonelik!, Simdi));
            await lisanslama.SaveChangesAsync();
        }

        // EF Remove izlenen bagimli uzerinde istemci-tarafli cascade kontrolune takilir;
        // Restrict davranisi DB'nin kendisinde dogrulanir.
        var silmeHatasi = await SqlHatasiBekleAsync(
            baglantiDizesi, $"DELETE FROM master.abonelik WHERE id = '{abonelikId}'");
        Assert.Equal(PostgresErrorCodes.RestrictViolation, silmeHatasi.SqlState);
        Assert.Equal("fk_lisans_abonelik", silmeHatasi.ConstraintName);
    }

    private static OdemeSaglayiciOlayi DogrulanmisOlay(Guid niyetId, string olayId) =>
        OdemeSaglayiciOlayi.DogrulanmisSonuctanUret(
            new SaglayiciOlayDogrulamaSonucu.Dogrulanmis(
                new DogrulanmisSaglayiciOlayVerisi(
                    niyetId, olayId, "payment.succeeded", Simdi, OdemeOlaySonucu.Basari)),
            Simdi)!;

    private async Task<string> GocUygulanmisVeritabaniAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var baglam = PostgreSqlKonteyneri.LicensingBaglamiOlustur(baglantiDizesi))
        {
            await baglam.Database.MigrateAsync();
        }

        await using (var baglam = PostgreSqlKonteyneri.BillingBaglamiOlustur(baglantiDizesi))
        {
            await baglam.Database.MigrateAsync();
        }

        return baglantiDizesi;
    }

    private static async Task<string[]> SatirlariOkuAsync(string baglantiDizesi, string sorgu)
    {
        var satirlar = new List<string>();
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sorgu, baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        while (await okuyucu.ReadAsync())
        {
            satirlar.Add(okuyucu.GetString(0));
        }

        return [.. satirlar];
    }

    private static async Task<PostgresException> SqlHatasiBekleAsync(string baglantiDizesi, string sql)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return await Assert.ThrowsAsync<PostgresException>(() => komut.ExecuteNonQueryAsync());
    }
}
