using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-59 AC1-6 / GS-TBP-59-01: Master semasi ve kisitlari gercek PostgreSQL uzerinde dogrulanir.
// Beklenen sema EF modelinden degil pg_catalog'dan okunur; migration gecmis tablosu karsilastirma disidir.
// TBP-60: tenant_veritabani baglanti metadata'si ve secret referansi kolonlari, kisitlari ve guvenli Down'i.
// TBP-61: tenant_provisioning_isi durum makinesi tablosu, kapali durum kumesi, tek-tenant tek-is
// unique kisiti, optimistic concurrency kolonu ve satir varken reddedilen Down'i.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class MasterVeritabaniEntegrasyonTests(PostgreSqlKonteyneri postgreSql)
{
    private const string IlkSemaMigrationi = "20261008000000_MasterTenantIlkSema";
    private const string MetadataMigrationi = "20261014000000_TenantVeritabaniBaglantiMetadatasi";
    private const string ProvisioningMigrationi = "20261210192018_TenantProvisioningIsiDurumMakinesi";
    private const string MigrationSurumuMigrationi = "20261210205507_TenantMigrationSurumuKaydi";
    private const string MigrationIsiMigrationi = "20261211044824_TenantMigrationIsiKuyrugu";
    private static readonly string[] TumMigrationlar =
        [IlkSemaMigrationi, MetadataMigrationi, ProvisioningMigrationi, MigrationSurumuMigrationi, MigrationIsiMigrationi];

    private static readonly string[] IlkSemaNesneleri =
    [
        "i:ix_tenant_veritabani_tenant_id",
        "i:pk_tenant",
        "i:pk_tenant_veritabani",
        "r:tenant",
        "r:tenant_veritabani",
    ];

    // Kimlikler uygulamada UUIDv7 uretilir: hicbir kolonda DB default'u, identity veya generated ifade yoktur.
    private static readonly string[] IlkSemaKolonlari =
    [
        "tenant.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "tenant_veritabani.id:uuid:notnull:varsayilan-yok:uretim-yok",
        "tenant_veritabani.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
    ];

    private static readonly string[] IlkSemaKisitlari =
    [
        "tenant.pk_tenant:PRIMARY KEY (id)",
        "tenant_veritabani.fk_tenant_veritabani_tenant:FOREIGN KEY (tenant_id) REFERENCES master.tenant(id) ON DELETE RESTRICT",
        "tenant_veritabani.pk_tenant_veritabani:PRIMARY KEY (id)",
    ];

    private static readonly string[] IlkSemaIndeksleri =
    [
        "CREATE UNIQUE INDEX ix_tenant_veritabani_tenant_id ON master.tenant_veritabani USING btree (tenant_id)",
        "CREATE UNIQUE INDEX pk_tenant ON master.tenant USING btree (id)",
        "CREATE UNIQUE INDEX pk_tenant_veritabani ON master.tenant_veritabani USING btree (id)",
    ];

    private const string HedefIndeksi = "ix_tenant_veritabani_sunucu_port_veritabani_adi";

    // TBP-60 tam olarak bes nullable metadata kolonu ekler; parola, connection string veya durum kolonu yoktur.
    // TBP-61 tenant_provisioning_isi tablosunu, uc indeksini ve pk'sini ekler.
    // TBP-66 tenant_migration_surumu registry tablosunu, iki indeksini ve pk'sini ekler.
    // TBP-67 tenant_migration_isi kuyruk tablosunu, uc indeksini (kuyruk, canli, hedef) ve pk'sini ekler.
    private static readonly string[] BeklenenNesneler =
        [.. IlkSemaNesneleri.Concat(
        [
            $"i:{HedefIndeksi}",
            "i:ix_tenant_migration_isi_kuyruk",
            "i:ix_tenant_migration_isi_tenant_canli",
            "i:ix_tenant_migration_isi_tenant_hedef",
            "i:ix_tenant_migration_surumu_surum_id",
            "i:ix_tenant_migration_surumu_tenant_id",
            "i:pk_tenant_migration_isi",
            "i:pk_tenant_migration_surumu",
            "i:ix_tenant_provisioning_isi_durum",
            "i:ix_tenant_provisioning_isi_tenant_id",
            "i:pk_tenant_provisioning_isi",
            "r:tenant_migration_isi",
            "r:tenant_migration_surumu",
            "r:tenant_provisioning_isi",
        ]).Order(StringComparer.Ordinal)];

    private static readonly string[] BeklenenKolonlar =
    [
        .. IlkSemaKolonlari.Concat(
        [
            "tenant_migration_isi.deneme_sayisi:integer:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.durum:character varying(16):notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.hedef_surum_id:character varying(128):notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.son_hata_kodu:character varying(128):null:varsayilan-yok:uretim-yok",
            "tenant_migration_isi.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_surumu.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_surumu.id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_surumu.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_surumu.surum_id:character varying(128):notnull:varsayilan-yok:uretim-yok",
            "tenant_migration_surumu.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.deneme_sayisi:integer:notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.durum:character varying(16):notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.guncelleme_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.olusturma_zamani:timestamp with time zone:notnull:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.son_hata_kodu:character varying(128):null:varsayilan-yok:uretim-yok",
            "tenant_provisioning_isi.tenant_id:uuid:notnull:varsayilan-yok:uretim-yok",
            "tenant_veritabani.kullanici_adi:character varying(63):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.port:integer:null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.secret_referansi:character varying(128):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.sunucu:character varying(253):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.veritabani_adi:character varying(63):null:varsayilan-yok:uretim-yok",
        ]).Order(StringComparer.Ordinal),
    ];

    private static readonly string[] BeklenenKisitlar =
    [
        .. IlkSemaKisitlari.Concat(
        [
            "tenant_veritabani.ck_tenant_veritabani_kullanici_adi:CHECK (((kullanici_adi)::text ~ '^[a-z_][a-z0-9_]*$'::text))",
            "tenant_veritabani.ck_tenant_veritabani_metadata_butunlugu:CHECK ((num_nulls(sunucu, port, veritabani_adi, kullanici_adi, secret_referansi) = ANY (ARRAY[0, 5])))",
            "tenant_veritabani.ck_tenant_veritabani_port:CHECK (((port >= 1) AND (port <= 65535)))",
            "tenant_veritabani.ck_tenant_veritabani_secret_referansi:CHECK (((secret_referansi)::text = (('tenants/'::text || (tenant_id)::text) || '/db'::text)))",
            "tenant_veritabani.ck_tenant_veritabani_sunucu:CHECK ((((sunucu)::text !~ '^[[:space:]]*$'::text) AND ((sunucu)::text !~ '[[:cntrl:]]'::text)))",
            "tenant_provisioning_isi.ck_tenant_provisioning_isi_deneme_sayisi:CHECK ((deneme_sayisi >= 0))",
            "tenant_provisioning_isi.ck_tenant_provisioning_isi_durum:CHECK (((durum)::text = ANY ((ARRAY['Kuyrukta'::character varying, 'Calisiyor'::character varying, 'Hatali'::character varying, 'Tamamlandi'::character varying, 'Basarisiz'::character varying, 'IptalEdildi'::character varying])::text[])))",
            "tenant_provisioning_isi.ck_tenant_provisioning_isi_son_hata_kodu:CHECK (((son_hata_kodu IS NULL) OR (length(btrim((son_hata_kodu)::text)) > 0)))",
            "tenant_provisioning_isi.fk_tenant_provisioning_isi_tenant:FOREIGN KEY (tenant_id) REFERENCES master.tenant(id) ON DELETE RESTRICT",
            "tenant_provisioning_isi.pk_tenant_provisioning_isi:PRIMARY KEY (id)",
            "tenant_migration_surumu.ck_tenant_migration_surumu_surum_id:CHECK (((surum_id)::text ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'::text))",
            "tenant_migration_surumu.fk_tenant_migration_surumu_tenant:FOREIGN KEY (tenant_id) REFERENCES master.tenant(id) ON DELETE RESTRICT",
            "tenant_migration_surumu.pk_tenant_migration_surumu:PRIMARY KEY (id)",
            "tenant_migration_isi.ck_tenant_migration_isi_deneme_sayisi:CHECK ((deneme_sayisi >= 0))",
            "tenant_migration_isi.ck_tenant_migration_isi_durum:CHECK (((durum)::text = ANY ((ARRAY['Kuyrukta'::character varying, 'Calisiyor'::character varying, 'Hatali'::character varying, 'Tamamlandi'::character varying, 'Basarisiz'::character varying, 'IptalEdildi'::character varying])::text[])))",
            "tenant_migration_isi.ck_tenant_migration_isi_hedef_surum_id:CHECK (((hedef_surum_id)::text ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'::text))",
            "tenant_migration_isi.ck_tenant_migration_isi_son_hata_kodu:CHECK (((son_hata_kodu IS NULL) OR (length(btrim((son_hata_kodu)::text)) > 0)))",
            "tenant_migration_isi.fk_tenant_migration_isi_tenant:FOREIGN KEY (tenant_id) REFERENCES master.tenant(id) ON DELETE RESTRICT",
            "tenant_migration_isi.pk_tenant_migration_isi:PRIMARY KEY (id)",
            "tenant_veritabani.ck_tenant_veritabani_veritabani_adi:CHECK (((veritabani_adi)::text ~ '^[a-z_][a-z0-9_]*$'::text))",
        ]).Order(StringComparer.Ordinal),
    ];

    private static readonly string[] BeklenenIndeksler =
    [
        .. IlkSemaIndeksleri.Concat(
        [
            $"CREATE UNIQUE INDEX {HedefIndeksi} ON master.tenant_veritabani USING btree (sunucu, port, veritabani_adi)",
            "CREATE INDEX ix_tenant_migration_isi_kuyruk ON master.tenant_migration_isi USING btree (durum, olusturma_zamani)",
            "CREATE UNIQUE INDEX ix_tenant_migration_isi_tenant_canli ON master.tenant_migration_isi USING btree (tenant_id) WHERE ((durum)::text = ANY ((ARRAY['Kuyrukta'::character varying, 'Calisiyor'::character varying, 'Hatali'::character varying])::text[]))",
            "CREATE UNIQUE INDEX ix_tenant_migration_isi_tenant_hedef ON master.tenant_migration_isi USING btree (tenant_id, hedef_surum_id)",
            "CREATE UNIQUE INDEX pk_tenant_migration_isi ON master.tenant_migration_isi USING btree (id)",
            "CREATE INDEX ix_tenant_migration_surumu_surum_id ON master.tenant_migration_surumu USING btree (surum_id)",
            "CREATE UNIQUE INDEX ix_tenant_migration_surumu_tenant_id ON master.tenant_migration_surumu USING btree (tenant_id)",
            "CREATE UNIQUE INDEX pk_tenant_migration_surumu ON master.tenant_migration_surumu USING btree (id)",
            "CREATE INDEX ix_tenant_provisioning_isi_durum ON master.tenant_provisioning_isi USING btree (durum)",
            "CREATE UNIQUE INDEX ix_tenant_provisioning_isi_tenant_id ON master.tenant_provisioning_isi USING btree (tenant_id)",
            "CREATE UNIQUE INDEX pk_tenant_provisioning_isi ON master.tenant_provisioning_isi USING btree (id)",
        ]).Order(StringComparer.Ordinal),
    ];

    // IlkSema + metadata kolonlari; provisioning tablosu henuz yok. MetadataDown reddedildiginde
    // provisioning Down coktan commit edilmistir: dogrulanan ara sema budur.
    private static readonly string[] MetadataSemasiNesneleri =
        [.. IlkSemaNesneleri.Append($"i:{HedefIndeksi}").Order(StringComparer.Ordinal)];

    private static readonly string[] MetadataSemasiKolonlari =
    [
        .. IlkSemaKolonlari.Concat(
        [
            "tenant_veritabani.kullanici_adi:character varying(63):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.port:integer:null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.secret_referansi:character varying(128):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.sunucu:character varying(253):null:varsayilan-yok:uretim-yok",
            "tenant_veritabani.veritabani_adi:character varying(63):null:varsayilan-yok:uretim-yok",
        ]).Order(StringComparer.Ordinal),
    ];

    private static readonly string[] MetadataSemasiKisitlari =
    [
        .. IlkSemaKisitlari.Concat(
        [
            "tenant_veritabani.ck_tenant_veritabani_kullanici_adi:CHECK (((kullanici_adi)::text ~ '^[a-z_][a-z0-9_]*$'::text))",
            "tenant_veritabani.ck_tenant_veritabani_metadata_butunlugu:CHECK ((num_nulls(sunucu, port, veritabani_adi, kullanici_adi, secret_referansi) = ANY (ARRAY[0, 5])))",
            "tenant_veritabani.ck_tenant_veritabani_port:CHECK (((port >= 1) AND (port <= 65535)))",
            "tenant_veritabani.ck_tenant_veritabani_secret_referansi:CHECK (((secret_referansi)::text = (('tenants/'::text || (tenant_id)::text) || '/db'::text)))",
            "tenant_veritabani.ck_tenant_veritabani_sunucu:CHECK ((((sunucu)::text !~ '^[[:space:]]*$'::text) AND ((sunucu)::text !~ '[[:cntrl:]]'::text)))",
            "tenant_veritabani.ck_tenant_veritabani_veritabani_adi:CHECK (((veritabani_adi)::text ~ '^[a-z_][a-z0-9_]*$'::text))",
        ]).Order(StringComparer.Ordinal),
    ];

    private static readonly string[] MetadataSemasiIndeksleri =
    [
        .. IlkSemaIndeksleri.Append(
            $"CREATE UNIQUE INDEX {HedefIndeksi} ON master.tenant_veritabani USING btree (sunucu, port, veritabani_adi)")
            .Order(StringComparer.Ordinal),
    ];

    private const string GecmisHaricNesneFiltresi = """
        n.nspname = 'master'
        AND c.relname <> '__EFMigrationsHistory'
        AND NOT EXISTS (
            SELECT 1 FROM pg_catalog.pg_index i
            JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
            WHERE i.indexrelid = c.oid AND t.relname = '__EFMigrationsHistory')
        """;

    [Fact]
    public async Task Migration_UpDownUp_SemayiKurarKaldirirVeAyniSekildeYenidenKurar()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var migrator = baglam.GetService<IMigrator>();

        await migrator.MigrateAsync();
        await BeklenenSemayiDogrulaAsync(baglantiDizesi);

        await migrator.MigrateAsync(Migration.InitialDatabase);
        Assert.Empty(await SatirlariOkuAsync(baglantiDizesi, NesneSorgusu));
        Assert.Empty(await baglam.Database.GetAppliedMigrationsAsync());

        await migrator.MigrateAsync();
        await BeklenenSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal(TumMigrationlar, await baglam.Database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task Migration_IkinciKezVeIdempotentScriptleTekrarUygulaninca_SemaVeGecmisDegismez()
    {
        var scriptliDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(scriptliDizesi))
        {
            var script = baglam.GetService<IMigrator>()
                .GenerateScript(options: MigrationsSqlGenerationOptions.Idempotent);
            await KomutCalistirAsync(scriptliDizesi, script);
            await KomutCalistirAsync(scriptliDizesi, script);

            await baglam.Database.MigrateAsync();
            Assert.Empty(await baglam.Database.GetPendingMigrationsAsync());
            Assert.Equal(TumMigrationlar, await baglam.Database.GetAppliedMigrationsAsync());
        }

        await BeklenenSemayiDogrulaAsync(scriptliDizesi);

        var migrateliDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(migrateliDizesi))
        {
            await baglam.Database.MigrateAsync();
            await baglam.Database.MigrateAsync();
            Assert.Equal(TumMigrationlar, await baglam.Database.GetAppliedMigrationsAsync());
        }

        await BeklenenSemayiDogrulaAsync(migrateliDizesi);
    }

    [Fact]
    public async Task Migration_UpOrtasindaHataEnjekteEdilince_TumDegisikliklerGeriAlinir()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        var hataEnjektoru = new UniqueIndeksHataEnjektoru();

        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi, hataEnjektoru))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => baglam.Database.MigrateAsync());
            Assert.True(hataEnjektoru.Tetiklendi);
            Assert.Empty(await baglam.Database.GetAppliedMigrationsAsync());
        }

        Assert.Empty(await SatirlariOkuAsync(baglantiDizesi, NesneSorgusu));

        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi))
        {
            await baglam.Database.MigrateAsync();
        }

        await BeklenenSemayiDogrulaAsync(baglantiDizesi);
    }

    // FK nedeniyle tenant_veritabani satiri tek basina olamaz; yalniz tenant satiri ayri vaka olarak denenir.
    // EF her migration'in Down'unu ayri transaction'da commit eder: metadata bosken metadata Down'u basarili olur,
    // ardindan ilk sema Down'u satir koruma kontroluyle reddedilir. Guvenli ara durum ilk semadir; veri kaybi yoktur.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task MigrationDown_MasterTablolarindaSatirVarken_MetadataGeriAlinirIlkSemaVeriKaybetmedenReddedilir(
        bool veritabaniKaydiVar)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var veritabani = TenantVeritabani.Olustur(tenant.Id);
        await KaydetAsync(baglantiDizesi, veritabaniKaydiVar ? [tenant, veritabani] : [tenant]);

        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi))
        {
            var hata = await MigrationHatasiBekleAsync(
                baglam.GetService<IMigrator>().MigrateAsync(Migration.InitialDatabase));

            Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
            Assert.Equal("TBP-59: master tenant tablolari bos degil; MasterTenantIlkSema geri alinamaz.", hata.MessageText);
            Assert.Equal([IlkSemaMigrationi], await baglam.Database.GetAppliedMigrationsAsync());
        }

        // Ilk sema dogrulamasi FK'yi ve metadata kolonlarinin, kisitlarinin ve hedef indeksinin kalktigini kapsar.
        await IlkSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal([tenant.Id.ToString()], await SatirlariOkuAsync(baglantiDizesi, "SELECT id::text FROM master.tenant"));
        Assert.Equal(
            veritabaniKaydiVar ? [$"{veritabani.Id}:{tenant.Id}"] : [],
            await SatirlariOkuAsync(baglantiDizesi, "SELECT id::text || ':' || tenant_id::text FROM master.tenant_veritabani"));
    }

    [Fact]
    public async Task Kimlikler_DomainFabrikalarindanDbContextIleKaydedilince_PostgreSqlde_UuidV7Olur()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        await KaydetAsync(baglantiDizesi, tenant, TenantVeritabani.Olustur(tenant.Id));

        // Surum PostgreSQL 18 uuid_extract_version ile DB'deki degerden okunur; .NET tarafi kanit sayilmaz.
        Assert.Equal(["7"], await SatirlariOkuAsync(baglantiDizesi, "SELECT uuid_extract_version(id)::text FROM master.tenant"));
        Assert.Equal(
            ["7"],
            await SatirlariOkuAsync(baglantiDizesi, "SELECT uuid_extract_version(id)::text FROM master.tenant_veritabani"));
    }

    [Fact]
    public async Task TenantSilme_BagliTenantVeritabaniVarken_RestrictIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        await KaydetAsync(baglantiDizesi, tenant, TenantVeritabani.Olustur(tenant.Id));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Remove(tenant);

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.RestrictViolation, hata.SqlState);
        Assert.Equal("fk_tenant_veritabani_tenant", hata.ConstraintName);
        Assert.Equal(1, await KayitSayisiAsync(baglantiDizesi, tenant.Id));
    }

    [Fact]
    public async Task TenantVeritabani_AyniTenantIcinIkinciKayit_UniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        await KaydetAsync(baglantiDizesi, tenant, TenantVeritabani.Olustur(tenant.Id));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantVeritabani.Olustur(tenant.Id));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ix_tenant_veritabani_tenant_id", hata.ConstraintName);
        Assert.Equal(1, await KayitSayisiAsync(baglantiDizesi, tenant.Id));
    }

    [Fact]
    public async Task TenantVeritabani_BilinmeyenTenantIcin_ForeignKeyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var bilinmeyenTenantId = Guid.CreateVersion7();

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantVeritabani.Olustur(bilinmeyenTenantId));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, hata.SqlState);
        Assert.Equal("fk_tenant_veritabani_tenant", hata.ConstraintName);
        Assert.Equal(0, await KayitSayisiAsync(baglantiDizesi, bilinmeyenTenantId));
    }

    [Fact]
    public async Task TenantVeritabani_AyniTenantIcinParalelIkiKayit_BiriCommitBiriUniqueRet()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        await KaydetAsync(baglantiDizesi, tenant);

        // Iki worker baglantiyi acip kaydi ekleyince bariyer acilir; ardindan ikisi ayni anda SaveChanges'e salinir.
        // Bekleme sureleri sinirlidir: bir worker hazirlikta duserse test asili kalmadan hata verir.
        const int workerSayisi = 2;
        var zamanAsimi = TimeSpan.FromSeconds(30);
        var hazirSayisi = 0;
        var hazir = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var baslangic = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var gorevler = Enumerable.Range(0, workerSayisi)
            .Select(_ => Task.Run(async () =>
            {
                await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
                try
                {
                    await baglam.Database.OpenConnectionAsync();
                    baglam.Add(TenantVeritabani.Olustur(tenant.Id));
                }
                catch (Exception hata)
                {
                    hazir.TrySetException(hata);
                    throw;
                }

                if (Interlocked.Increment(ref hazirSayisi) == workerSayisi)
                {
                    hazir.TrySetResult();
                }

                await baslangic.Task.WaitAsync(zamanAsimi);
                try
                {
                    await baglam.SaveChangesAsync();
                    return (PostgresException?)null;
                }
                catch (DbUpdateException hata)
                {
                    return Assert.IsType<PostgresException>(hata.InnerException);
                }
            }))
            .ToArray();
        try
        {
            await hazir.Task.WaitAsync(zamanAsimi);
            Assert.Equal(workerSayisi, Volatile.Read(ref hazirSayisi));
            baslangic.SetResult();
        }
        finally
        {
            // Bariyer basarisizsa bekleyen worker'lar serbest kalir; SetResult sonrasi etkisizdir.
            baslangic.TrySetCanceled();
        }

        var sonuclar = await Task.WhenAll(gorevler).WaitAsync(zamanAsimi);

        Assert.Single(sonuclar, sonuc => sonuc is null);
        var ret = Assert.Single(sonuclar, sonuc => sonuc is not null)!;
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ret.SqlState);
        Assert.Equal("ix_tenant_veritabani_tenant_id", ret.ConstraintName);
        Assert.Equal(1, await KayitSayisiAsync(baglantiDizesi, tenant.Id));
    }

    [Fact]
    public async Task MetadataMigration_OncedenVarOlanIkiSatirla_SatirlariKoruyupMetadatayiBosBirakir()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var migrator = baglam.GetService<IMigrator>();
        await migrator.MigrateAsync(IlkSemaMigrationi);
        await IlkSemayiDogrulaAsync(baglantiDizesi);
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 2);

        await migrator.MigrateAsync();

        await BeklenenSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal(TumMigrationlar, await baglam.Database.GetAppliedMigrationsAsync());
        Assert.Equal(BosMetadataSatirlari(satirlar), await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    [Fact]
    public async Task Metadata_GecerliVeTamDoldurulunca_KabulEdilirVeDomainTipineOkunur()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var (veritabaniId, tenantId) = (await SatirlariEkleAsync(baglantiDizesi, 1))[0];

        await KomutCalistirAsync(baglantiDizesi, MetadataYazSql(veritabaniId));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var kayit = await baglam.Set<TenantVeritabani>().SingleAsync();
        Assert.Equal(tenantId, kayit.TenantId);
        Assert.Equal("pg-tenant-01.test.invalid", kayit.Sunucu);
        Assert.Equal(5432, kayit.Port);
        Assert.Equal("tenant_db_01", kayit.VeritabaniAdi);
        Assert.Equal("tenant_kullanici_01", kayit.KullaniciAdi);
        Assert.Equal($"tenants/{tenantId}/db", kayit.SecretReferansi);
    }

    [Theory]
    [InlineData("sunucu")]
    [InlineData("port")]
    [InlineData("veritabani_adi")]
    [InlineData("kullanici_adi")]
    [InlineData("secret_referansi")]
    public async Task Metadata_KismiDoldurulunca_ButunlukKisitiylaReddedilir(string bosKolon)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 1);

        var hata = await SqlHatasiBekleAsync(baglantiDizesi, MetadataYazSql(satirlar[0].VeritabaniId, bosKolon, "NULL"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal("ck_tenant_veritabani_metadata_butunlugu", hata.ConstraintName);
        Assert.Equal(BosMetadataSatirlari(satirlar), await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    // Ifadeler sentetiktir; kontrol karakterleri chr() ile, yanlis tenant referansi rastgele UUID ile uretilir.
    [Theory]
    [InlineData("port", "0", "ck_tenant_veritabani_port")]
    [InlineData("port", "-5432", "ck_tenant_veritabani_port")]
    [InlineData("port", "65536", "ck_tenant_veritabani_port")]
    [InlineData("veritabani_adi", "''", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("veritabani_adi", "'Tenant_db'", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("veritabani_adi", "'1tenant_db'", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("veritabani_adi", "'tenant-db'", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("veritabani_adi", "'tenant_db_ş'", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("veritabani_adi", "'tenant_db' || chr(10)", "ck_tenant_veritabani_veritabani_adi")]
    [InlineData("kullanici_adi", "''", "ck_tenant_veritabani_kullanici_adi")]
    [InlineData("kullanici_adi", "'Tenant_kullanici'", "ck_tenant_veritabani_kullanici_adi")]
    [InlineData("kullanici_adi", "'tenant kullanici'", "ck_tenant_veritabani_kullanici_adi")]
    [InlineData("kullanici_adi", "'tenant_kullanıcı'", "ck_tenant_veritabani_kullanici_adi")]
    [InlineData("sunucu", "''", "ck_tenant_veritabani_sunucu")]
    [InlineData("sunucu", "'   '", "ck_tenant_veritabani_sunucu")]
    [InlineData("sunucu", "'pg-tenant' || chr(9) || '01.test.invalid'", "ck_tenant_veritabani_sunucu")]
    [InlineData("sunucu", "'pg-tenant-01.test.invalid' || chr(10)", "ck_tenant_veritabani_sunucu")]
    [InlineData("sunucu", "'pg-tenant-01.test.invalid' || chr(127)", "ck_tenant_veritabani_sunucu")]
    [InlineData("secret_referansi", "'tenants/' || gen_random_uuid()::text || '/db'", "ck_tenant_veritabani_secret_referansi")]
    [InlineData("secret_referansi", "'tenants/' || upper(tenant_id::text) || '/db'", "ck_tenant_veritabani_secret_referansi")]
    [InlineData("secret_referansi", "'tenants/' || tenant_id::text || '/db/'", "ck_tenant_veritabani_secret_referansi")]
    [InlineData("secret_referansi", "'tenants/' || tenant_id::text || '/parola'", "ck_tenant_veritabani_secret_referansi")]
    [InlineData("secret_referansi", "' tenants/' || tenant_id::text || '/db'", "ck_tenant_veritabani_secret_referansi")]
    public async Task Metadata_GecersizDegerle_IlgiliKisitlaReddedilir(string kolon, string ifade, string beklenenKisit)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 1);

        var hata = await SqlHatasiBekleAsync(baglantiDizesi, MetadataYazSql(satirlar[0].VeritabaniId, kolon, ifade));

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal(beklenenKisit, hata.ConstraintName);
        Assert.Equal(BosMetadataSatirlari(satirlar), await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    [Theory]
    [InlineData("sunucu", 254)]
    [InlineData("veritabani_adi", 64)]
    [InlineData("kullanici_adi", 64)]
    public async Task Metadata_UzunlukSiniriAsilinca_Reddedilir(string kolon, int uzunluk)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 1);

        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi, MetadataYazSql(satirlar[0].VeritabaniId, kolon, $"repeat('a', {uzunluk})"));

        Assert.Equal(PostgresErrorCodes.StringDataRightTruncation, hata.SqlState);
        Assert.Equal(BosMetadataSatirlari(satirlar), await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    [Fact]
    public async Task Metadata_IkiTenantAyniSunucuPortVeritabaniHedefinde_UniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 2);
        await KomutCalistirAsync(baglantiDizesi, MetadataYazSql(satirlar[0].VeritabaniId));

        var hata = await SqlHatasiBekleAsync(baglantiDizesi, MetadataYazSql(satirlar[1].VeritabaniId));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal(HedefIndeksi, hata.ConstraintName);
        Assert.Equal(
            ["bos", "dolu"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                "SELECT CASE WHEN sunucu IS NULL THEN 'bos' ELSE 'dolu' END FROM master.tenant_veritabani"));

        // Ayni sunucu ve veritabani adi farkli portta ayri hedeftir.
        await KomutCalistirAsync(baglantiDizesi, MetadataYazSql(satirlar[1].VeritabaniId, "port", "5433"));
    }

    // TBP-61 sonrasi: IlkSema'ya inerken provisioning Down once calisir ve bos tabloyu dusurur;
    // metadata Down dolu metadata nedeniyle reddeder. Korunan ara durum Metadata semasidir.
    [Fact]
    public async Task MetadataDown_DoluMetadataVarken_ProvisioningDuserMetadataReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 2);
        await KomutCalistirAsync(baglantiDizesi, MetadataYazSql(satirlar[0].VeritabaniId));
        var oncekiSatirlar = await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu);

        await using (var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi))
        {
            var hata = await MigrationHatasiBekleAsync(baglam.GetService<IMigrator>().MigrateAsync(IlkSemaMigrationi));

            Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
            Assert.Equal(MetadataDownHataMesaji, hata.MessageText);
            Assert.Equal([IlkSemaMigrationi, MetadataMigrationi], await baglam.Database.GetAppliedMigrationsAsync());
        }

        await MetadataSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal(oncekiSatirlar, await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    // Down'un ACCESS EXCLUSIVE kilidi, kontrol aninda commit edilmemis metadata yazimini bekletir.
    // Kilit olmasaydi kontrol bos metadata gorur, DROP COLUMN commit sonrasi dolu metadata'yi silerdi.
    [Fact]
    public async Task MetadataDown_EszamanliCommitEdilmemisMetadataYazimi_KilidiBekleyipReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 2);
        var zamanAsimi = TimeSpan.FromSeconds(30);

        await using var yazici = new NpgsqlConnection(baglantiDizesi);
        await yazici.OpenAsync();
        await using var islem = await yazici.BeginTransactionAsync();
        await using (var komut = new NpgsqlCommand(MetadataYazSql(satirlar[0].VeritabaniId), yazici, islem))
        {
            await komut.ExecuteNonQueryAsync();
        }

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var down = baglam.GetService<IMigrator>().MigrateAsync(IlkSemaMigrationi);
        await KilitBeklemesiniBekleAsync(baglantiDizesi, down, zamanAsimi);
        await islem.CommitAsync();

        var hata = await MigrationHatasiBekleAsync(down.WaitAsync(zamanAsimi));

        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
        Assert.Equal(MetadataDownHataMesaji, hata.MessageText);
        Assert.Equal([IlkSemaMigrationi, MetadataMigrationi], await baglam.Database.GetAppliedMigrationsAsync());
        await MetadataSemayiDogrulaAsync(baglantiDizesi);
        string[] beklenenSatirlar =
        [
            .. BosMetadataSatirlari(satirlar[1..])
                .Append($"{satirlar[0].VeritabaniId}:{satirlar[0].TenantId}:pg-tenant-01.test.invalid|5432|tenant_db_01|tenant_kullanici_01|tenants/{satirlar[0].TenantId}/db")
                .Order(StringComparer.Ordinal),
        ];
        Assert.Equal(beklenenSatirlar, await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    [Fact]
    public async Task MetadataDown_TumMetadataBosken_KolonlariKaldirirSatirlariVeIlkSemayiKorur()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var satirlar = await SatirlariEkleAsync(baglantiDizesi, 2);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var migrator = baglam.GetService<IMigrator>();
        await migrator.MigrateAsync(IlkSemaMigrationi);

        await IlkSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal([IlkSemaMigrationi], await baglam.Database.GetAppliedMigrationsAsync());
        string[] beklenenSatirlar =
            [.. satirlar.Select(satir => $"{satir.VeritabaniId}:{satir.TenantId}").Order(StringComparer.Ordinal)];
        Assert.Equal(
            beklenenSatirlar,
            await SatirlariOkuAsync(baglantiDizesi, "SELECT id::text || ':' || tenant_id::text FROM master.tenant_veritabani"));

        await migrator.MigrateAsync();
        await BeklenenSemayiDogrulaAsync(baglantiDizesi);
        Assert.Equal(BosMetadataSatirlari(satirlar), await SatirlariOkuAsync(baglantiDizesi, MetadataSatirSorgusu));
    }

    // TBP-61: durum makinesi tablosunun kalicilik, referansiyel butunluk ve kisit kanitlari.
    [Fact]
    public async Task ProvisioningIsi_DomainFabrikasiIleKaydedilince_DbUzerindenAyniSekildeOkunur()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var isi = TenantProvisioningIsi.KuyrugaAl(tenant.Id, simdi);
        await KaydetAsync(baglantiDizesi, tenant, isi);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var kayit = await baglam.Set<TenantProvisioningIsi>().SingleAsync();
        Assert.Equal(isi.Id, kayit.Id);
        Assert.Equal(tenant.Id, kayit.TenantId);
        Assert.Equal(ProvisioningDurumu.Kuyrukta, kayit.Durum);
        Assert.Equal(0, kayit.DenemeSayisi);
        Assert.Null(kayit.SonHataKodu);
        Assert.Equal(simdi, kayit.OlusturmaZamani);
        Assert.Equal(["7"], await SatirlariOkuAsync(baglantiDizesi, "SELECT uuid_extract_version(id)::text FROM master.tenant_provisioning_isi"));
    }

    [Fact]
    public async Task ProvisioningIsi_GecisSonrasiKaydedilince_DbDurumVeDenemeyiYansitir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var isi = TenantProvisioningIsi.KuyrugaAl(tenant.Id, simdi);
        isi.CalistirmayaAl(simdi.AddMinutes(1));
        isi.HataIleDusur("PRV_DB_BAGLANTI", simdi.AddMinutes(2));
        await KaydetAsync(baglantiDizesi, tenant, isi);

        Assert.Equal(
            [$"{isi.Id}:Hatali:1:PRV_DB_BAGLANTI"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                "SELECT id::text || ':' || durum || ':' || deneme_sayisi::text || ':' || son_hata_kodu FROM master.tenant_provisioning_isi"));
    }

    [Fact]
    public async Task ProvisioningIsi_AyniTenantIcinIkinciIs_UniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantProvisioningIsi.KuyrugaAl(tenant.Id, simdi));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantProvisioningIsi.KuyrugaAl(tenant.Id, simdi));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ix_tenant_provisioning_isi_tenant_id", hata.ConstraintName);
    }

    [Fact]
    public async Task ProvisioningIsi_BilinmeyenTenantIcin_ForeignKeyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantProvisioningIsi.KuyrugaAl(Guid.CreateVersion7(), DateTimeOffset.UtcNow));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, hata.SqlState);
        Assert.Equal("fk_tenant_provisioning_isi_tenant", hata.ConstraintName);
    }

    [Theory]
    [InlineData("'Bilinmeyen'", "ck_tenant_provisioning_isi_durum")]
    [InlineData("'kuyrukta'", "ck_tenant_provisioning_isi_durum")]
    [InlineData("''", "ck_tenant_provisioning_isi_durum")]
    public async Task ProvisioningIsi_GecersizDurumDegeri_CheckKisitiylaReddedilir(string durumIfadesi, string beklenenKisit)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        await KomutCalistirAsync(baglantiDizesi, $"INSERT INTO master.tenant (id) VALUES ('{tenantId}')");

        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi,
            $"""
            INSERT INTO master.tenant_provisioning_isi (id, tenant_id, durum, deneme_sayisi, olusturma_zamani, guncelleme_zamani)
            VALUES ('{Guid.CreateVersion7()}', '{tenantId}', {durumIfadesi}, 0, now(), now())
            """);

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal(beklenenKisit, hata.ConstraintName);
    }

    [Fact]
    public async Task ProvisioningIsi_EszamanliGuncelleme_ConcurrencyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantProvisioningIsi.KuyrugaAl(tenant.Id, simdi));

        await using var baglam1 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await using var baglam2 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var isi1 = await baglam1.Set<TenantProvisioningIsi>().SingleAsync();
        var isi2 = await baglam2.Set<TenantProvisioningIsi>().SingleAsync();

        isi1.CalistirmayaAl(simdi.AddMinutes(1));
        await baglam1.SaveChangesAsync();

        isi2.CalistirmayaAl(simdi.AddMinutes(1));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => baglam2.SaveChangesAsync());
    }

    [Fact]
    public async Task ProvisioningDown_SatirVarken_TabloyuKoruyupReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var isi = TenantProvisioningIsi.KuyrugaAl(tenant.Id, DateTimeOffset.UtcNow);
        await KaydetAsync(baglantiDizesi, tenant, isi);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var hata = await MigrationHatasiBekleAsync(
            baglam.GetService<IMigrator>().MigrateAsync(MetadataMigrationi));

        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
        Assert.Equal(ProvisioningDownHataMesaji, hata.MessageText);
        // MigrationIsi ve MigrationSurumu Down'lari bos tabloda commit edilir; reddedilen
        // Provisioning Down'dur: uygulanmis ilk uc migration ve iki yeni tablo haric sema kalir.
        Assert.Equal(
            [IlkSemaMigrationi, MetadataMigrationi, ProvisioningMigrationi],
            await baglam.Database.GetAppliedMigrationsAsync());
        await BeklenenSemayiDogrulaAsync(baglantiDizesi, "tenant_migration_surumu", "tenant_migration_isi");
    }

    [Fact]
    public async Task MigrationSurumu_KayitVeYukseltme_DbSatiriniYansitir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var surum = TenantMigrationSurumu.Olustur(tenant.Id, "20261211000000_Taban", simdi);
        await KaydetAsync(baglantiDizesi, tenant, surum);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var kayit = await baglam.Set<TenantMigrationSurumu>().SingleAsync();
        Assert.Equal(surum.Id, kayit.Id);
        Assert.Equal(tenant.Id, kayit.TenantId);
        Assert.Equal("20261211000000_Taban", kayit.SurumId);
        Assert.Equal(simdi, kayit.OlusturmaZamani);

        kayit.SurumYukselt("20261211010000_IsletmeTablolari", simdi.AddMinutes(5));
        await baglam.SaveChangesAsync();

        Assert.Equal(
            [$"{surum.Id}:{tenant.Id}:20261211010000_IsletmeTablolari"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                "SELECT id::text || ':' || tenant_id::text || ':' || surum_id FROM master.tenant_migration_surumu"));
        Assert.Equal(["7"], await SatirlariOkuAsync(baglantiDizesi, "SELECT uuid_extract_version(id)::text FROM master.tenant_migration_surumu"));
    }

    [Fact]
    public async Task MigrationSurumu_AyniTenantIcinIkinciKayit_UniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantMigrationSurumu.Olustur(tenant.Id, "20261211000000_Taban", simdi));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantMigrationSurumu.Olustur(tenant.Id, "20261211010000_Ileri", simdi));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ix_tenant_migration_surumu_tenant_id", hata.ConstraintName);
    }

    [Fact]
    public async Task MigrationSurumu_BilinmeyenTenantIcin_ForeignKeyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantMigrationSurumu.Olustur(Guid.CreateVersion7(), "20261211000000_Taban", DateTimeOffset.UtcNow));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, hata.SqlState);
        Assert.Equal("fk_tenant_migration_surumu_tenant", hata.ConstraintName);
    }

    [Theory]
    [InlineData("''")]
    [InlineData("'   '")]
    public async Task MigrationSurumu_BosSurumId_CheckKisitiylaReddedilir(string surumIdIfadesi)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        await KomutCalistirAsync(baglantiDizesi, $"INSERT INTO master.tenant (id) VALUES ('{tenantId}')");

        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi,
            $"""
            INSERT INTO master.tenant_migration_surumu (id, tenant_id, surum_id, olusturma_zamani, guncelleme_zamani)
            VALUES ('{Guid.CreateVersion7()}', '{tenantId}', {surumIdIfadesi}, now(), now())
            """);

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal("ck_tenant_migration_surumu_surum_id", hata.ConstraintName);
    }

    [Fact]
    public async Task MigrationSurumu_EszamanliGuncelleme_ConcurrencyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantMigrationSurumu.Olustur(tenant.Id, "20261211000000_Taban", simdi));

        await using var baglam1 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await using var baglam2 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var surum1 = await baglam1.Set<TenantMigrationSurumu>().SingleAsync();
        var surum2 = await baglam2.Set<TenantMigrationSurumu>().SingleAsync();

        surum1.SurumYukselt("20261211010000_Ileri", simdi.AddMinutes(1));
        await baglam1.SaveChangesAsync();

        surum2.SurumYukselt("20261211020000_DahailerI", simdi.AddMinutes(1));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => baglam2.SaveChangesAsync());
    }

    [Fact]
    public async Task MigrationSurumuDown_SatirVarken_TabloyuKoruyupReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var surum = TenantMigrationSurumu.Olustur(tenant.Id, "20261211000000_Taban", DateTimeOffset.UtcNow);
        await KaydetAsync(baglantiDizesi, tenant, surum);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var hata = await MigrationHatasiBekleAsync(
            baglam.GetService<IMigrator>().MigrateAsync(ProvisioningMigrationi));

        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
        Assert.Equal(MigrationSurumuDownHataMesaji, hata.MessageText);
        Assert.Equal(
            [IlkSemaMigrationi, MetadataMigrationi, ProvisioningMigrationi, MigrationSurumuMigrationi],
            await baglam.Database.GetAppliedMigrationsAsync());
        await BeklenenSemayiDogrulaAsync(baglantiDizesi, "tenant_migration_isi");
    }

    private const string MigrationSurumuDownHataMesaji =
        "TBP-66: tenant migration surumu tablosu bos degil; TenantMigrationSurumuKaydi geri alinamaz.";

    [Fact]
    public async Task MigrationIsi_KayitVeGecisler_DbSatiriniYansitir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var isi = TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi);
        isi.CalistirmayaAl(simdi.AddMinutes(1));
        isi.HataIleDusur("MIG_UYGULAMA_HATASI", simdi.AddMinutes(2));
        await KaydetAsync(baglantiDizesi, tenant, isi);

        Assert.Equal(
            [$"{isi.Id}:{tenant.Id}:20261211000000_Taban:Hatali:1:MIG_UYGULAMA_HATASI"],
            await SatirlariOkuAsync(
                baglantiDizesi,
                """
                SELECT id::text || ':' || tenant_id::text || ':' || hedef_surum_id || ':' || durum
                    || ':' || deneme_sayisi::text || ':' || son_hata_kodu
                FROM master.tenant_migration_isi
                """));
        Assert.Equal(["7"], await SatirlariOkuAsync(baglantiDizesi, "SELECT uuid_extract_version(id)::text FROM master.tenant_migration_isi"));
    }

    [Fact]
    public async Task MigrationIsi_AyniTenantVeHedef_UniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        // Ayni (tenant, hedef) cifti ikinci kez kuyrulanamaz; terminal olsa bile kayit tektir.
        var biten = TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi);
        biten.CalistirmayaAl(simdi);
        biten.Tamamla(simdi);
        baglam.Add(biten);

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ix_tenant_migration_isi_tenant_hedef", hata.ConstraintName);
    }

    [Fact]
    public async Task MigrationIsi_AyniTenantIcinIkinciCanliIs_KismiUniqueIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi));

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211010000_Ileri", simdi));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.UniqueViolation, hata.SqlState);
        Assert.Equal("ix_tenant_migration_isi_tenant_canli", hata.ConstraintName);
    }

    [Fact]
    public async Task MigrationIsi_IlkIsTerminalOlunca_IkinciCanliIsKabulEdilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        var biten = TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi);
        biten.CalistirmayaAl(simdi);
        biten.Tamamla(simdi);
        var ikinci = TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211010000_Ileri", simdi);
        await KaydetAsync(baglantiDizesi, tenant, biten, ikinci);

        Assert.Equal(
            ["Kuyrukta", "Tamamlandi"],
            await SatirlariOkuAsync(baglantiDizesi, "SELECT durum FROM master.tenant_migration_isi"));
    }

    [Fact]
    public async Task MigrationIsi_BilinmeyenTenantIcin_ForeignKeyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.Add(TenantMigrationIsi.KuyrugaAl(Guid.CreateVersion7(), "20261211000000_Taban", DateTimeOffset.UtcNow));

        var hata = await PostgreSqlHatasiBekleAsync(baglam);

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, hata.SqlState);
        Assert.Equal("fk_tenant_migration_isi_tenant", hata.ConstraintName);
    }

    [Theory]
    [InlineData("'Bilinmeyen'", "ck_tenant_migration_isi_durum")]
    [InlineData("'kuyrukta'", "ck_tenant_migration_isi_durum")]
    public async Task MigrationIsi_GecersizDurumDegeri_CheckKisitiylaReddedilir(string durumIfadesi, string beklenenKisit)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        await KomutCalistirAsync(baglantiDizesi, $"INSERT INTO master.tenant (id) VALUES ('{tenantId}')");

        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi,
            $"""
            INSERT INTO master.tenant_migration_isi (id, tenant_id, hedef_surum_id, durum, deneme_sayisi, olusturma_zamani, guncelleme_zamani)
            VALUES ('{Guid.CreateVersion7()}', '{tenantId}', '20261211000000_Taban', {durumIfadesi}, 0, now(), now())
            """);

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal(beklenenKisit, hata.ConstraintName);
    }

    [Theory]
    [InlineData("'Taban'")]
    [InlineData("'2026121100000X_Ad'")]
    [InlineData("'   '")]
    public async Task MigrationIsi_BicimDisiHedefSurum_CheckKisitiylaReddedilir(string hedefIfadesi)
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenantId = Guid.CreateVersion7();
        await KomutCalistirAsync(baglantiDizesi, $"INSERT INTO master.tenant (id) VALUES ('{tenantId}')");

        var hata = await SqlHatasiBekleAsync(
            baglantiDizesi,
            $"""
            INSERT INTO master.tenant_migration_isi (id, tenant_id, hedef_surum_id, durum, deneme_sayisi, olusturma_zamani, guncelleme_zamani)
            VALUES ('{Guid.CreateVersion7()}', '{tenantId}', {hedefIfadesi}, 'Kuyrukta', 0, now(), now())
            """);

        Assert.Equal(PostgresErrorCodes.CheckViolation, hata.SqlState);
        Assert.Equal("ck_tenant_migration_isi_hedef_surum_id", hata.ConstraintName);
    }

    [Fact]
    public async Task MigrationIsi_EszamanliGuncelleme_ConcurrencyIleReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var simdi = DateTimeOffset.UtcNow;
        await KaydetAsync(baglantiDizesi, tenant, TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", simdi));

        await using var baglam1 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await using var baglam2 = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var isi1 = await baglam1.Set<TenantMigrationIsi>().SingleAsync();
        var isi2 = await baglam2.Set<TenantMigrationIsi>().SingleAsync();

        isi1.CalistirmayaAl(simdi.AddMinutes(1));
        await baglam1.SaveChangesAsync();

        isi2.CalistirmayaAl(simdi.AddMinutes(1));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => baglam2.SaveChangesAsync());
    }

    [Fact]
    public async Task MigrationIsiDown_SatirVarken_TabloyuKoruyupReddedilir()
    {
        var baglantiDizesi = await GocUygulanmisVeritabaniAsync();
        var tenant = Tenant.Olustur();
        var isi = TenantMigrationIsi.KuyrugaAl(tenant.Id, "20261211000000_Taban", DateTimeOffset.UtcNow);
        await KaydetAsync(baglantiDizesi, tenant, isi);

        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        var hata = await MigrationHatasiBekleAsync(
            baglam.GetService<IMigrator>().MigrateAsync(MigrationSurumuMigrationi));

        Assert.Equal(PostgresErrorCodes.ObjectNotInPrerequisiteState, hata.SqlState);
        Assert.Equal(MigrationIsiDownHataMesaji, hata.MessageText);
        Assert.Equal(TumMigrationlar, await baglam.Database.GetAppliedMigrationsAsync());
        await BeklenenSemayiDogrulaAsync(baglantiDizesi);
    }

    private const string MigrationIsiDownHataMesaji =
        "TBP-67: tenant migration isi tablosu bos degil; TenantMigrationIsiKuyrugu geri alinamaz.";

    private const string ProvisioningDownHataMesaji =
        "TBP-61: tenant provisioning is tablosu bos degil; TenantProvisioningIsiDurumMakinesi geri alinamaz.";

    private const string MetadataDownHataMesaji =
        "TBP-60: tenant_veritabani baglanti metadata'si dolu; TenantVeritabaniBaglantiMetadatasi geri alinamaz.";

    // Eksik metadata NULL birlestirmesiyle 'bos' gorunur; butunluk kisiti kismi satiri zaten engeller.
    private const string MetadataSatirSorgusu = """
        SELECT id::text || ':' || tenant_id::text || ':' || coalesce(
            sunucu || '|' || port::text || '|' || veritabani_adi || '|' || kullanici_adi || '|' || secret_referansi, 'bos')
        FROM master.tenant_veritabani
        """;

    private static readonly (string Kolon, string Ifade)[] GecerliMetadata =
    [
        ("sunucu", "'pg-tenant-01.test.invalid'"),
        ("port", "5432"),
        ("veritabani_adi", "'tenant_db_01'"),
        ("kullanici_adi", "'tenant_kullanici_01'"),
        ("secret_referansi", "'tenants/' || tenant_id::text || '/db'"),
    ];

    private static string MetadataYazSql(Guid veritabaniId, string? degisenKolon = null, string? degisenIfade = null) =>
        $"""
        UPDATE master.tenant_veritabani
        SET {string.Join(", ", GecerliMetadata.Select(m => $"{m.Kolon} = {(m.Kolon == degisenKolon ? degisenIfade : m.Ifade)}"))}
        WHERE id = '{veritabaniId}'
        """;

    private static string[] BosMetadataSatirlari(IEnumerable<(Guid VeritabaniId, Guid TenantId)> satirlar) =>
        [.. satirlar.Select(satir => $"{satir.VeritabaniId}:{satir.TenantId}:bos").Order(StringComparer.Ordinal)];

    // Satirlar yalniz ilk sema kolonlariyla SQL'den eklenir; boylece migration oncesi ve sonrasi ayni yardimci calisir.
    private static async Task<(Guid VeritabaniId, Guid TenantId)[]> SatirlariEkleAsync(string baglantiDizesi, int adet)
    {
        var satirlar = Enumerable.Range(0, adet).Select(_ => (Guid.CreateVersion7(), Guid.CreateVersion7())).ToArray();
        await KomutCalistirAsync(
            baglantiDizesi,
            string.Concat(satirlar.Select(satir =>
                $"INSERT INTO master.tenant (id) VALUES ('{satir.Item2}'); " +
                $"INSERT INTO master.tenant_veritabani (id, tenant_id) VALUES ('{satir.Item1}', '{satir.Item2}');")));
        return satirlar;
    }

    private static async Task<PostgresException> SqlHatasiBekleAsync(string baglantiDizesi, string sql) =>
        await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(baglantiDizesi, sql));

    // Npgsql execution strategy migration hatasini InvalidOperationException ile sarar.
    private static async Task<PostgresException> MigrationHatasiBekleAsync(Task migration)
    {
        var sarmalayici = await Assert.ThrowsAsync<InvalidOperationException>(() => migration);
        return Assert.IsType<PostgresException>(sarmalayici.InnerException);
    }

    private static async Task KilitBeklemesiniBekleAsync(string baglantiDizesi, Task migration, TimeSpan zamanAsimi)
    {
        const string sorgu = """
            SELECT 'bekliyor'
            FROM pg_catalog.pg_locks l
            JOIN pg_catalog.pg_class c ON c.oid = l.relation
            WHERE NOT l.granted AND l.mode = 'AccessExclusiveLock' AND c.relname = 'tenant_veritabani'
                AND l.database = (SELECT oid FROM pg_catalog.pg_database WHERE datname = current_database())
            """;
        var bitis = DateTime.UtcNow + zamanAsimi;
        while ((await SatirlariOkuAsync(baglantiDizesi, sorgu)).Length == 0)
        {
            Assert.False(migration.IsCompleted, "Down kilit beklemeden tamamlandi.");
            Assert.True(DateTime.UtcNow < bitis, "Down tenant_veritabani kilidini beklemeye baslamadi.");
            await Task.Delay(50);
        }
    }

    private const string NesneSorgusu = $"""
        SELECT c.relkind::text || ':' || c.relname
        FROM pg_catalog.pg_class c
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE {GecmisHaricNesneFiltresi}
        """;

    private const string KolonSorgusu = """
        SELECT c.relname || '.' || a.attname || ':' || pg_catalog.format_type(a.atttypid, a.atttypmod)
            || ':' || CASE WHEN a.attnotnull THEN 'notnull' ELSE 'null' END
            || ':' || CASE WHEN a.atthasdef THEN 'varsayilan-var' ELSE 'varsayilan-yok' END
            || ':' || CASE WHEN a.attidentity = '' AND a.attgenerated = '' THEN 'uretim-yok' ELSE 'uretim-var' END
        FROM pg_catalog.pg_attribute a
        JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relkind = 'r' AND c.relname <> '__EFMigrationsHistory'
            AND a.attnum > 0 AND NOT a.attisdropped
        """;

    private const string KisitSorgusu = """
        SELECT c.relname || '.' || con.conname || ':' || pg_catalog.pg_get_constraintdef(con.oid)
        FROM pg_catalog.pg_constraint con
        JOIN pg_catalog.pg_class c ON c.oid = con.conrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relname <> '__EFMigrationsHistory' AND con.contype <> 'n'
        """;

    private const string IndeksSorgusu = """
        SELECT pg_catalog.pg_get_indexdef(i.indexrelid)
        FROM pg_catalog.pg_index i
        JOIN pg_catalog.pg_class c ON c.oid = i.indrelid
        JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
        WHERE n.nspname = 'master' AND c.relname <> '__EFMigrationsHistory'
        """;

    private static Task BeklenenSemayiDogrulaAsync(string baglantiDizesi, params string[] haricTablolar) =>
        haricTablolar.Length == 0
            ? SemayiDogrulaAsync(baglantiDizesi, BeklenenNesneler, BeklenenKolonlar, BeklenenKisitlar, BeklenenIndeksler)
            : SemayiDogrulaAsync(
                baglantiDizesi,
                TabloHaric(BeklenenNesneler, haricTablolar),
                TabloHaric(BeklenenKolonlar, haricTablolar),
                TabloHaric(BeklenenKisitlar, haricTablolar),
                TabloHaric(BeklenenIndeksler, haricTablolar));

    // Down geri alinmis tablolarin beklentisi: tablo, kolonlari, kisitlari ve indeksleri disarida kalir.
    private static string[] TabloHaric(string[] beklenen, string[] haricTablolar) =>
        [.. beklenen.Where(satir => !haricTablolar.Any(tablo => satir.Contains(tablo, StringComparison.Ordinal)))];

    private static Task MetadataSemayiDogrulaAsync(string baglantiDizesi) =>
        SemayiDogrulaAsync(baglantiDizesi, MetadataSemasiNesneleri, MetadataSemasiKolonlari, MetadataSemasiKisitlari, MetadataSemasiIndeksleri);

    private static Task IlkSemayiDogrulaAsync(string baglantiDizesi) =>
        SemayiDogrulaAsync(baglantiDizesi, IlkSemaNesneleri, IlkSemaKolonlari, IlkSemaKisitlari, IlkSemaIndeksleri);

    private static async Task SemayiDogrulaAsync(
        string baglantiDizesi, string[] nesneler, string[] kolonlar, string[] kisitlar, string[] indeksler)
    {
        Assert.Equal(nesneler, await SatirlariOkuAsync(baglantiDizesi, NesneSorgusu));
        Assert.Equal(kolonlar, await SatirlariOkuAsync(baglantiDizesi, KolonSorgusu));
        Assert.Equal(kisitlar, await SatirlariOkuAsync(baglantiDizesi, KisitSorgusu));
        Assert.Equal(indeksler, await SatirlariOkuAsync(baglantiDizesi, IndeksSorgusu));
    }

    private static async Task<string[]> SatirlariOkuAsync(string baglantiDizesi, string sorgu)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sorgu, baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        var satirlar = new List<string>();
        while (await okuyucu.ReadAsync())
        {
            satirlar.Add(okuyucu.GetString(0));
        }

        return [.. satirlar.Order(StringComparer.Ordinal)];
    }

    private static async Task KomutCalistirAsync(string baglantiDizesi, string sql)
    {
        await using var baglanti = new NpgsqlConnection(baglantiDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }

    private async Task<string> GocUygulanmisVeritabaniAsync()
    {
        var baglantiDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        await baglam.Database.MigrateAsync();
        return baglantiDizesi;
    }

    private static async Task KaydetAsync(string baglantiDizesi, params object[] varliklar)
    {
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        baglam.AddRange(varliklar);
        await baglam.SaveChangesAsync();
    }

    private static async Task<PostgresException> PostgreSqlHatasiBekleAsync(MasterVeritabaniBaglami baglam)
    {
        var hata = await Assert.ThrowsAsync<DbUpdateException>(() => baglam.SaveChangesAsync());
        return Assert.IsType<PostgresException>(hata.InnerException);
    }

    private static async Task<int> KayitSayisiAsync(string baglantiDizesi, Guid tenantId)
    {
        await using var baglam = PostgreSqlKonteyneri.BaglamOlustur(baglantiDizesi);
        return await baglam.Set<TenantVeritabani>().CountAsync(veritabani => veritabani.TenantId == tenantId);
    }

    // Up'in son adimi olan unique index olusturma komutunda hata firlatir; onceki adimlar geri alinmalidir.
    private sealed class UniqueIndeksHataEnjektoru : DbCommandInterceptor
    {
        public bool Tetiklendi { get; private set; }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("CREATE UNIQUE INDEX ix_tenant_veritabani_tenant_id", StringComparison.Ordinal))
            {
                Tetiklendi = true;
                throw new InvalidOperationException("Enjekte edilmis migration hatasi.");
            }

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
