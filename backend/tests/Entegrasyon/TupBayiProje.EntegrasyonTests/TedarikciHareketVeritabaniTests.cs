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

// TBP-113 / SOT-INV-002 + SOT-CYL-001: tedarikci dolu kabul ve bos
// iade hareketleri tek-tarafli turlerdir; fazladan taraf yazimi
// yazici ve DB kisitinda reddedilir (canonical tur anlamini korur,
// gizli transfer yazimi engellenir). Tur bazli durum zorunlulugu da
// DB'de derinlemesine savunulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TedarikciHareketVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_StokHareketTekTarafSurumu_KisitlariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokHareketTekTarafSurumu);

        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 4 + Inventory 4.
        Assert.Equal(21, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Yazici_TedarikciyeBosIade_DepoBosunuDusurur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        // Onceki sayim duzeltmesiyle depoya 5 bos girisi.
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.SayimFarkDuzeltme,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Bos, 5, "sayim-seed");
        // Tedarikciye 3 bos iade — depo bosu 5 -> 2.
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            fikstur.DepoLokasyonId, StokDurumu.Bos, null, null, 3, "iade-1");

        Assert.Equal(
            2, await BakiyeAsync(baglam, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.Equal(
            0, await BakiyeAsync(baglam, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task Yazici_TekTarafliTurlerde_FazladanTarafReddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);

        // TedariktenDoluKabul'de kaynak taraf verilemez — kabulun
        // kaynagi disaridir, lokasyon degildir.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            fikstur.DepoLokasyonId, StokDurumu.Dolu,
            fikstur.DepoLokasyonId, StokDurumu.Dolu, 1, "k1"));
        // TedarikciyeBosIade'de hedef taraf verilemez.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            fikstur.DepoLokasyonId, StokDurumu.Bos,
            fikstur.DepoLokasyonId, StokDurumu.Bos, 1, "i1"));
        // SayimFarkDuzeltme iki tarafli yazilamaz (transfer degildir).
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.SayimFarkDuzeltme,
            fikstur.DepoLokasyonId, StokDurumu.Bos,
            fikstur.AracLokasyonId, StokDurumu.Bos, 1, "s1"));
        // SayimFarkDuzeltme tarafsiz da yazilamaz.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.SayimFarkDuzeltme,
            null, null, null, null, 1, "s2"));
    }

    [Fact]
    public async Task Yazici_TedarikciyeBosIade_YonVeDurumuZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);

        // Iadenin kaynagi Depo'dur — arac lokasyonu reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            fikstur.AracLokasyonId, StokDurumu.Bos, null, null, 1, "i2"));
        // Iade kaynagi Bos olmalidir — dolu iade reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            fikstur.DepoLokasyonId, StokDurumu.Dolu, null, null, 1, "i3"));
        // Kaynak taraf zorunlu.
        await Assert.ThrowsAsync<InvalidOperationException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            null, null, null, null, 1, "i4"));
    }

    [Fact]
    public async Task Yazici_TedarikciyeBosIade_YetersizBakiyeReddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        // Olmayan Bos bakiyesinden iade — projection trigger'i
        // ck_bakiye_miktar; EF trigger hatasini DbUpdateException'a sarar.
        var hata = await Assert.ThrowsAsync<DbUpdateException>(() => yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
            fikstur.DepoLokasyonId, StokDurumu.Bos, null, null, 1, "i5"));
        Assert.Equal("23514", Assert.IsType<PostgresException>(hata.InnerException).SqlState);
    }

    [Fact]
    public async Task DbKisitlari_TekUcluVeTedarikDurumuZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        foreach (var (sql, beklenen) in new[]
        {
            // ck_hareket_tek_uclu: kabulde kaynak taraf verilemez.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Dolu', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 't1', now())", "23514"),
            // ck_hareket_tek_uclu: iade hedefi yazilamaz.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedarikciyeBosIade', '{fikstur.DepoLokasyonId}', 'Bos', '{fikstur.DepoLokasyonId}', 'Bos', 1, 't2', now())", "23514"),
            // ck_hareket_tek_uclu: sayim duzeltmesi iki tarafli olamaz.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'SayimFarkDuzeltme', '{fikstur.DepoLokasyonId}', 'Bos', '{fikstur.AracLokasyonId}', 'Bos', 1, 't3', now())", "23514"),
            // ck_hareket_tedarik_durum: kabul hedefi Dolu olmak zorunda.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Bos', 1, 't4', now())", "23514"),
            // ck_hareket_tedarik_durum: iade kaynagi Bos olmak zorunda.
            ("INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
             $"kaynak_lokasyon_id, kaynak_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
             $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
             $"'TedarikciyeBosIade', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 't5', now())", "23514"),
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal(beklenen, hata.SqlState);
        }

        // Yasal tek-tarafli kayitlar kisitlardan gecmeye devam eder.
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.stok_hareket (id, isletme_id, tup_turu_id, hareket_turu, " +
            $"hedef_lokasyon_id, hedef_durumu, miktar, hareket_anahtari, olusturma_zamani) VALUES " +
            $"('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
            $"'TedariktenDoluKabul', '{fikstur.DepoLokasyonId}', 'Dolu', 1, 't6', now())");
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
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokHareketTekTarafSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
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

        await using (var baglam = new CylindersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        StokLokasyon depoLokasyon, aracLokasyon;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
            aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Simdi);
            baglam.StokLokasyonlar.AddRange(depoLokasyon, aracLokasyon);
            await baglam.SaveChangesAsync();
        }

        return new Fikstur(isletme.Id, tupTuru.Id, depoLokasyon.Id, aracLokasyon.Id);
    }

    private sealed record Fikstur(
        Guid IsletmeId, Guid TupTuruId, Guid DepoLokasyonId, Guid AracLokasyonId);

    private static InventoryTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task<int> KayitSayisiAsync(string dize, string tablo) =>
        int.Parse(
            await TekDegerSorAsync(dize, $"SELECT count(*) FROM {tablo}"),
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (await komut.ExecuteScalarAsync())?.ToString() ?? string.Empty;
    }
}
