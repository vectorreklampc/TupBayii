using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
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

// TBP-115 / SOT-INV-003 / ADR-005: rebuild determinizmi (ayni
// ledger ayni projection), drift tespit/onarim ve negatif kanitlar.
// Drift sessizce duzeltilemez — her calisma stok_uyum'a iz birakir;
// duzeltme yalnizca stok_bakiye_rebuild ile yapilir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class StokUyumTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_StokUyumSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokUyumSurumu);

        Assert.True(await TabloVarMiAsync(dize, "stok_uyum"));
        // TenantOps 9 + Customers 4 + Pricing 1 + Cylinders 3 + Inventory 6.
        Assert.Equal(23, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Uyum_DriftsizLedgerlaUyumlu_KayitYazarDriftYok()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        var sonuc = await new StokBakiyeUyumlastirici(BaglamOlustur(dize, tenantBaglami))
            .UyumlaAsync(fikstur.IsletmeId, onar: true);

        Assert.False(sonuc.DriftVar);
        Assert.Empty(sonuc.Farklar);
        Assert.False(sonuc.Onarildi);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var uyum = Assert.Single(await oku.StokUyumlar.ToListAsync());
        Assert.False(uyum.DriftVar);
        Assert.Equal(0, uyum.KalemSayisi);
        Assert.Equal("drift yok", uyum.Detay);
    }

    [Fact]
    public async Task Uyum_DriftiTespitEder_OnarimRebuildIleDuzeltir()
    {
        // Drift senaryosu: projection'da bir satir bozulur, ledger'da
        // izi olmayan fazla satir eklenir (trigger gecici kapatilir —
        // tutarlilik denetimi drift'li yazima izin vermez). Uyum
        // ikisini de tespit eder; rebuild ledger'dan duzeltir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        var hayaletLokasyon = fikstur.MusteriLokasyonId;
        await KomutCalistirAsync(dize,
            "ALTER TABLE tup.stok_bakiye DISABLE TRIGGER trg_bakiye_dogrudan; " +
            $"UPDATE tup.stok_bakiye SET miktar = 99 WHERE isletme_id = '{fikstur.IsletmeId}' " +
            $"AND lokasyon_id = '{fikstur.DepoLokasyonId}' AND stok_durumu = 'Dolu'; " +
            "INSERT INTO tup.stok_bakiye (isletme_id, lokasyon_id, tup_turu_id, stok_durumu, " +
            $"miktar, guncelleme_zamani) VALUES ('{fikstur.IsletmeId}', '{hayaletLokasyon}', " +
            $"'{fikstur.TupTuruId}', 'Bos', 7, now()); " +
            "ALTER TABLE tup.stok_bakiye ENABLE TRIGGER trg_bakiye_dogrudan");

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var sonuc = await new StokBakiyeUyumlastirici(baglam)
            .UyumlaAsync(fikstur.IsletmeId, onar: true);

        Assert.True(sonuc.DriftVar);
        Assert.True(sonuc.Onarildi);
        Assert.Equal(2, sonuc.Farklar.Count);
        Assert.Contains(sonuc.Farklar, f =>
            f.LokasyonId == fikstur.DepoLokasyonId && f.Durum == StokDurumu.Dolu
            && f.DefterDegeri == 6 && f.ProjectionDegeri == 99);
        Assert.Contains(sonuc.Farklar, f =>
            f.LokasyonId == hayaletLokasyon && f.Durum == StokDurumu.Bos
            && f.DefterDegeri == 0 && f.ProjectionDegeri == 7);

        var uyum = Assert.Single(await baglam.StokUyumlar.ToListAsync());
        Assert.True(uyum.DriftVar);
        Assert.Equal(2, uyum.KalemSayisi);
        Assert.True(uyum.Onarildi);

        // Rebuild sonrasi projection ledger'la esit ve hayalet satir silindi.
        Assert.Equal(6, await BakiyeAsync(baglam, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(0, await BakiyeAsync(baglam, hayaletLokasyon, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.DoesNotContain(
            await baglam.StokBakiyeler.ToListAsync(),
            b => b.LokasyonId == hayaletLokasyon && b.StokDurumu == StokDurumu.Bos);
    }

    [Fact]
    public async Task Uyum_TespitOnarmazsaProjectionDegismez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);
        await KomutCalistirAsync(dize,
            "ALTER TABLE tup.stok_bakiye DISABLE TRIGGER trg_bakiye_dogrudan; " +
            $"UPDATE tup.stok_bakiye SET miktar = 99 WHERE isletme_id = '{fikstur.IsletmeId}' " +
            $"AND lokasyon_id = '{fikstur.DepoLokasyonId}' AND stok_durumu = 'Dolu'; " +
            "ALTER TABLE tup.stok_bakiye ENABLE TRIGGER trg_bakiye_dogrudan");

        var sonuc = await new StokBakiyeUyumlastirici(BaglamOlustur(dize, tenantBaglami))
            .UyumlaAsync(fikstur.IsletmeId, onar: false);

        Assert.True(sonuc.DriftVar);
        Assert.False(sonuc.Onarildi);
        Assert.Single(sonuc.Farklar);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        // Tespit modunda projection'a dokunulmaz.
        Assert.Equal(99, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        var uyum = Assert.Single(await oku.StokUyumlar.ToListAsync());
        Assert.True(uyum.DriftVar);
        Assert.False(uyum.Onarildi);
    }

    [Fact]
    public async Task Rebuild_AyniLedgerdanAyniProjectionIkiKezUretir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        // Ilk goruntu (tum anahtarlar: miktar + zaman).
        var ilkGoruntu = await BakiyeGoruntusuAsync(dize, fikstur.IsletmeId);

        await KomutCalistirAsync(dize, $"SELECT tup.stok_bakiye_rebuild('{fikstur.IsletmeId}')");
        var ikinciGoruntu = await BakiyeGoruntusuAsync(dize, fikstur.IsletmeId);

        await KomutCalistirAsync(dize, $"SELECT tup.stok_bakiye_rebuild('{fikstur.IsletmeId}')");
        var ucuncuGoruntu = await BakiyeGoruntusuAsync(dize, fikstur.IsletmeId);

        // Ayni ledger'dan ayni projection: miktar VE zaman damgasi dahil.
        Assert.Equal(ilkGoruntu, ikinciGoruntu);
        Assert.Equal(ikinciGoruntu, ucuncuGoruntu);
    }

    [Fact]
    public async Task Kisit_DogrudanBakiyeYazimi_TutarsizDegerleReddedilir()
    {
        // Guard flag degil deger denetimidir: ledger netiyle (ve
        // zaman damgasiyla) birebir ayni olmayan yazim reddedilir.
        // set_config ile flag acma denemesi bypass uretmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        foreach (var sql in new[]
        {
            $"UPDATE tup.stok_bakiye SET miktar = 0 WHERE isletme_id = '{fikstur.IsletmeId}'",
            "SELECT set_config('tup.rebuild_izni','1',true); " +
            $"UPDATE tup.stok_bakiye SET miktar = 99 WHERE isletme_id = '{fikstur.IsletmeId}' " +
            $"AND lokasyon_id = '{fikstur.DepoLokasyonId}' AND stok_durumu = 'Dolu'",
            // Anahtar tasiymasi eski kovayi sessizce dusururdu.
            $"UPDATE tup.stok_bakiye SET lokasyon_id = '{fikstur.AracLokasyonId}' " +
            $"WHERE isletme_id = '{fikstur.IsletmeId}' AND lokasyon_id = '{fikstur.DepoLokasyonId}' " +
            "AND stok_durumu = 'Dolu'",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("P0001", hata.SqlState);
        }
    }

    [Fact]
    public async Task Uyum_BuyukDriftte_DetayKirpilirKayitYineDuser()
    {
        // detay 4000 char sinirli; cok farkli drift'te kayit hata
        // vermeden duser ve kalan farklar sayiyla isaretlenir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        const int hayaletAdedi = 60;
        var hayaletler = Enumerable.Range(0, hayaletAdedi)
            .Select(_ => StokLokasyon.AracIcinOlustur(fikstur.IsletmeId, Guid.CreateVersion7(), Simdi))
            .ToList();
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.StokLokasyonlar.AddRange(hayaletler);
            await baglam.SaveChangesAsync();
        }

        await KomutCalistirAsync(dize,
            "ALTER TABLE tup.stok_bakiye DISABLE TRIGGER trg_bakiye_dogrudan; " +
            "INSERT INTO tup.stok_bakiye (isletme_id, lokasyon_id, tup_turu_id, stok_durumu, " +
            "miktar, guncelleme_zamani) " +
            $"SELECT '{fikstur.IsletmeId}', id, '{fikstur.TupTuruId}', 'Bos', 7, now() " +
            $"FROM tup.stok_lokasyon WHERE turu = 'Arac' AND id <> '{fikstur.AracLokasyonId}'; " +
            "ALTER TABLE tup.stok_bakiye ENABLE TRIGGER trg_bakiye_dogrudan");

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var sonuc = await new StokBakiyeUyumlastirici(oku)
            .UyumlaAsync(fikstur.IsletmeId, onar: false);

        Assert.Equal(hayaletAdedi, sonuc.Farklar.Count);
        var uyum = Assert.Single(await oku.StokUyumlar.ToListAsync());
        Assert.Equal(hayaletAdedi, uyum.KalemSayisi);
        Assert.True(uyum.Detay.Length <= 4000);
        Assert.Contains("fark daha", uyum.Detay);
    }

    [Fact]
    public async Task Uyum_KilitHareketInsertiniBloklar_LedgerDondurulur()
    {
        // Uyum transaction'i SHARE ROW EXCLUSIVE kilit tutarken
        // yeni hareket INSERT'i bekler — rapor ile rebuild ayni
        // ledger'i gorur.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);

        await using var kilitli = new NpgsqlConnection(dize);
        await kilitli.OpenAsync();
        await using var islem = await kilitli.BeginTransactionAsync();
        await using (var kilit = new NpgsqlCommand(
            "LOCK TABLE tup.stok_hareket IN SHARE ROW EXCLUSIVE MODE", kilitli, islem))
        {
            await kilit.ExecuteNonQueryAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize,
            "SET statement_timeout = '1s'; " +
            $"INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
            "kaynak_lokasyon_id, kaynak_durumu, hedef_lokasyon_id, hedef_durumu, miktar, " +
            $"hareket_anahtari, olusturma_zamani) VALUES ('{Guid.CreateVersion7()}', " +
            $"'{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'TedariktenDoluKabul', NULL, NULL, " +
            $"'{fikstur.DepoLokasyonId}', 'Dolu', 1, 'kilitli-deneme', now())"));
        Assert.Equal("57014", hata.SqlState);

        await islem.RollbackAsync();
    }

    [Fact]
    public async Task Kisit_StokUyumAppendOnlydir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await new StokBakiyeUyumlastirici(BaglamOlustur(dize, tenantBaglami))
            .UyumlaAsync(fikstur.IsletmeId, onar: false);

        foreach (var sql in new[]
        {
            "UPDATE tup.stok_uyum SET detay = 'degisti'",
            "DELETE FROM tup.stok_uyum",
            "TRUNCATE tup.stok_uyum",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("P0001", hata.SqlState);
        }
    }

    [Fact]
    public async Task Izolasyon_BaskaIsletmeRebuildi_MevcutSatirlaraDokunmaz()
    {
        // ux_isletme_tek tek isletmeye izin verir; baska isletme_id ile
        // cagrilan rebuild WHERE filtresi geregi mevcut satirlara
        // dokunmaz (cross-isletme yazim FK zinciriyle de engellidir).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await SeedHareketleriYazAsync(dize, tenantBaglami, fikstur);
        var once = await BakiyeGoruntusuAsync(dize, fikstur.IsletmeId);

        await KomutCalistirAsync(dize, $"SELECT tup.stok_bakiye_rebuild('{Guid.CreateVersion7()}')");

        var sonra = await BakiyeGoruntusuAsync(dize, fikstur.IsletmeId);
        Assert.Equal(once, sonra);
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokUyumSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, "Musteri A.S.", null, null, Simdi);
        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        var aracId = Guid.CreateVersion7();

        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Depolar.Add(depo);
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

        await using (var baglam = new CylindersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        StokLokasyon depoLokasyon, aracLokasyon, musteriLokasyon;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
            aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Simdi);
            musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            baglam.StokLokasyonlar.AddRange(depoLokasyon, aracLokasyon, musteriLokasyon);
            await baglam.SaveChangesAsync();
        }

        return new Fikstur(
            isletme.Id, tupTuru.Id, depoLokasyon.Id, aracLokasyon.Id, musteriLokasyon.Id);
    }

    private sealed record Fikstur(
        Guid IsletmeId, Guid TupTuruId, Guid DepoLokasyonId, Guid AracLokasyonId, Guid MusteriLokasyonId);

    private static InventoryTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    // Depo dolu 10 -> araca 4 -> musteriye 2 teslim + 2 bos alim:
    // depo=6 Dolu, arac=2 Dolu + 2 Bos, musteri=0 Dolu.
    private static async Task SeedHareketleriYazAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur)
    {
        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 10, "kabul-1");
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
            fikstur.DepoLokasyonId, StokDurumu.Dolu,
            fikstur.AracLokasyonId, StokDurumu.Dolu, 4, "yukle-1");
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.AractanMusteriyeTeslim,
            fikstur.AracLokasyonId, StokDurumu.Dolu,
            fikstur.MusteriLokasyonId, StokDurumu.Dolu, 2, "teslim-1");
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.MusteridenBosAlim,
            fikstur.MusteriLokasyonId, StokDurumu.Dolu,
            fikstur.AracLokasyonId, StokDurumu.Bos, 2, "alim-1");
    }

    private static async Task<int> BakiyeAsync(
        InventoryTenantVeritabaniBaglami baglam, Guid lokasyonId, Guid tupTuruId, StokDurumu durum) =>
        await baglam.StokBakiyeler
            .Where(b => b.LokasyonId == lokasyonId && b.TupTuruId == tupTuruId && b.StokDurumu == durum)
            .Select(b => (int?)b.Miktar)
            .SingleOrDefaultAsync() ?? 0;

    // Tum bakiye satirlari: determinizm karsilastirmasi miktar + zaman
    // damgasi dahil (now() kullanilsaydi iki rebuild ayrilirdi).
    private static async Task<List<string>> BakiyeGoruntusuAsync(string dize, Guid isletmeId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT lokasyon_id || '|' || tup_turu_id || '|' || stok_durumu || '|' || " +
            "miktar || '|' || guncelleme_zamani FROM tup.stok_bakiye " +
            $"WHERE isletme_id = '{isletmeId}' ORDER BY 1",
            baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        var satirlar = new List<string>();
        while (await okuyucu.ReadAsync())
        {
            satirlar.Add(okuyucu.GetString(0));
        }

        return satirlar;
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
