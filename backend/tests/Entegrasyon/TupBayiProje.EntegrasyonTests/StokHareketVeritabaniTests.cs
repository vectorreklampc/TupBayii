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

// TBP-109 / SOT-INV-002..003 / INV-STK-001..005: hareket defteri
// append-only'dir; projection yalniz defter trigger'iyla ve ayni
// transaction'da yazilir; bilesik FK'ler ve unique anahtarlar veri
// katmaninda zorlanir.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class StokHareketVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_StokHareketSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokHareketSurumu);

        Assert.True(await TabloVarMiAsync(dize, "stok_hareket"));
        Assert.True(await TabloVarMiAsync(dize, "stok_bakiye"));
        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 2 + Inventory 2.
        Assert.Equal(17, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Yazici_Hareketler_ProjectionaAyniTransactiondaYansir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yazici = new StokHareketYazici(baglam);
            // Tedarikten 10 dolu kabul — depo bakiyesi 0 -> 10.
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 10, "kabul-1");
            // Depodan araca 4 dolu — depo 10 -> 6, arac 0 -> 4.
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 4, "yukle-1");
            // Aractan musteriye 2 dolu teslim — musterinin dolu emaneti artar.
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.AractanMusteriyeTeslim,
                fikstur.AracLokasyonId, StokDurumu.Dolu,
                fikstur.MusteriLokasyonId, StokDurumu.Dolu, 2, "teslim-1");
            // Musteriden 2 bos alim — emanet dolu bakiyesinden duser,
            // araca bos olarak girer.
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.MusteridenBosAlim,
                fikstur.MusteriLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Bos, 2, "alim-1");
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(6, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(2, await BakiyeAsync(oku, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(0, await BakiyeAsync(oku, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(2, await BakiyeAsync(oku, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.Equal(4, await oku.StokHareketler.CountAsync());
    }

    [Fact]
    public async Task Yazici_Atomiklik_EksiBakiyeHareketiyleBirlikteGeriAlinir()
    {
        // ck_bakiye_miktar: kaynak bakiyesini asan hareket trigger'da
        // kirilir; hareket kaydi da ayni transaction'da geri alinir
        // (INV-STK-005).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 3, "kabul-1");

        // Depoda 3 varken 5 araca yuklenemez — bakiye eksi olamaz; EF
        // trigger hatasini DbUpdateException'a sarar.
        var hata = await Assert.ThrowsAsync<DbUpdateException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 5, "yukle-1"));
        Assert.Equal("23514", Assert.IsType<PostgresException>(hata.InnerException).SqlState);

        Assert.Equal(1, await baglam.StokHareketler.CountAsync());
        Assert.Equal(3, await BakiyeAsync(baglam, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task Yazici_YonKurali_UyusmayanLokasyonuReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);

        // Tedarikten kabulun hedefi Depo'dur — arac lokasyonu reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.AracLokasyonId, StokDurumu.Dolu, 1, "k1"));
        // Kabulun hedef durumu Dolu'dur — Bos reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Bos, 1, "k1b"));
        // DepodanAraca kaynagi Depo'dur — musteri lokasyonu reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.MusteriLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 1, "k2"));
        // Olmayan lokasyon kimligi reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                Guid.CreateVersion7(), StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 1, "k3"));
        // Transferde iki tarafin durumu esit olmalidir — ayni tupler
        // durum degistirmez.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Bos, 1, "k4"));

        Assert.Equal(0, await baglam.StokHareketler.CountAsync());
    }

    [Fact]
    public async Task Kisit_HareketDefteriAppendOnlydir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yazici = new StokHareketYazici(baglam);
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 5, "kabul-1");
        }

        // UPDATE ve DELETE trigger'da engellenir (append-only).
        var guncelle = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(dize, "UPDATE tup.stok_hareket SET miktar = 99"));
        Assert.Equal("P0001", guncelle.SqlState);
        var sil = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(dize, "DELETE FROM tup.stok_hareket"));
        Assert.Equal("P0001", sil.SqlState);
    }

    [Fact]
    public async Task Kisit_BakiyeDogruydanYazim_Reddedilir()
    {
        // SOT-INV-003: ledger disi bakiye set etme veri katmaninda engelli.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yazici = new StokHareketYazici(baglam);
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 5, "kabul-1");
        }

        var guncelle = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"UPDATE tup.stok_bakiye SET miktar = 0 WHERE lokasyon_id = '{fikstur.DepoLokasyonId}'"));
        Assert.Equal("P0001", guncelle.SqlState);
        // Ledger disi bakiye satiri eklemek de engelli.
        var ekle = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.stok_bakiye (isletme_id, lokasyon_id, tup_turu_id, stok_durumu, miktar, guncelleme_zamani) VALUES " +
                $"('{fikstur.IsletmeId}', '{fikstur.DepoLokasyonId}', '{fikstur.TupTuruId}', 'Bos', 99, now())"));
        Assert.Equal("P0001", ekle.SqlState);
        var sil = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"DELETE FROM tup.stok_bakiye WHERE lokasyon_id = '{fikstur.DepoLokasyonId}'"));
        Assert.Equal("P0001", sil.SqlState);
    }

    [Fact]
    public async Task Kisit_TekrarliAnahtarVeIkinciTersKayit_Reddedilir()
    {
        // ux_hareket_anahtar: ayni isletmede ayni anahtar tek kayit.
        // ux_hareket_ters_tek: bir hareketin tek ters kaydi olur.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        StokHareket orijinal;

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var yazici = new StokHareketYazici(baglam);
            orijinal = await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 5, "kabul-1");
            // Ters kayit: kabulun aynasi — kaynaktan (depodan) duser.
            await yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TersKayit,
                fikstur.DepoLokasyonId, StokDurumu.Dolu, null, null, 5, "ters-1",
                tersKayitId: orijinal.Id);
        }

        var anahtarHatasi = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
                "hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
                $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
                $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 'kabul-1', now())"));
        Assert.Equal("23505", anahtarHatasi.SqlState);

        var tersHatasi = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
                "kaynak_lokasyon_id, kaynak_durumu, miktar, hareket_anahtari, ters_kayit_id, olusturma_zamani) VALUES " +
                $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
                $"'TersKayit', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 'ters-2', '{orijinal.Id}', now())"));
        Assert.Equal("23505", tersHatasi.SqlState);
    }

    [Fact]
    public async Task Kisit_BilesikFkveYonKisitlari_Reddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        foreach (var (sql, beklenen) in new[]
        {
            // ck_hareket_yon: iki lokasyon da bos olamaz.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             "'DepodanAraca', 1, 'y1', now())", "23514"),
            // ck_hareket_hedef_durum: kapali kume disi durum.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Yarim', 1, 'y2', now())", "23514"),
            // ck_hareket_hedef_durum: durum lokasyonsuz gelemez.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'DepodanAraca', '{fikstur.DepoLokasyonId}', 'Dolu', 'Dolu', 1, 'y2b', now())", "23514"),
            // ck_hareket_miktar: sifir miktar.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Dolu', 0, 'y3', now())", "23514"),
            // fk_hareket_hedef: (rastgele isletme, gercek lokasyon) eslesmez.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{fikstur.TupTuruId}', " +
             $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 'y4', now())", "23503"),
            // ck_hareket_transfer_durum: transferde iki tarafin durumu
            // aynidir — Dolu->Bos transfer reddedilir.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'DepodanAraca', '{fikstur.DepoLokasyonId}', 'Dolu', '{fikstur.AracLokasyonId}', 'Bos', 1, 'y5', now())", "23514"),
            // ck_hareket_iki_uclu: iki-uclu turlerde hedefsiz kaynak yazimi
            // reddedilir (NULL karsilastirma acik kapisini kapatir).
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'DepodanAraca', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 'y6', now())", "23514"),
            // ck_hareket_iki_uclu: teslimde kaynaksiz hedef de reddedilir.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'AractanMusteriyeTeslim', '{fikstur.MusteriLokasyonId}', 'Dolu', 1, 'y7', now())", "23514"),
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal(beklenen, hata.SqlState);
        }
    }

    private static async Task<int> BakiyeAsync(
        InventoryTenantVeritabaniBaglami baglam, Guid lokasyonId, Guid tupTuruId, StokDurumu durum) =>
        await baglam.StokBakiyeler
            .Where(b => b.LokasyonId == lokasyonId && b.TupTuruId == tupTuruId && b.StokDurumu == durum)
            .Select(b => (int?)b.Miktar)
            .SingleOrDefaultAsync() ?? 0;

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokHareketSurumu);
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
