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

// TBP-114 / INV-STK-005: oversell, duplicate claim ve eszamanli
// guncelleme yarislari veri katmaninda engellenir (check-then-act yok).
// Kutuplu transferde iki taraf anahtar sirasina gore islenir — circular
// wait olusmaz; deterministik kanit icin trigger iki anahtar islemi
// arasina pg_sleep konmus bir kopyayla kosulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class StokEszamanlilikTests(PostgreSqlKonteyneri postgreSql)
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
    public async Task UygulaAsync_StokKilitSirasiSurumu_FonksiyonlariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokKilitSirasiSurumu);

        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 2 + Inventory 5.
        // TenantOps 9 + Customers 4 + Pricing 1 + Cylinders 3 + Inventory 5.
        Assert.Equal(22, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task EszamanliOversell_IkinciCekimVeriKatmanindaReddedilir()
    {
        // Bakiye 10; iki yazici ayni anda 7'ser dusmeye calisir. Satir
        // kilidi serilestirir; ikincisi 3'ten -4'e duser ve
        // ck_bakiye_miktar (23514) ile reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluBakiyeVerAsync(dize, tenantBaglami, fikstur, 10);

        Func<StokHareketYazici, Task<StokHareket>> cekim = yazici =>
            yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 7,
                $"cek-{Guid.CreateVersion7():N}");
        var sonuclar = await EszamanliYazAsync(dize, tenantBaglami, cekim, cekim);

        Assert.Equal(1, sonuclar.Count(s => s is null));
        var hata = Assert.Single(sonuclar.OfType<DbUpdateException>());
        Assert.Equal("23514", Assert.IsType<PostgresException>(hata.InnerException).SqlState);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(3, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(7, await BakiyeAsync(oku, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        // 1 kabul + 1 basarili cekim — reddedilenin defter kaydi geri alindi.
        Assert.Equal(2, await oku.StokHareketler.CountAsync());
    }

    [Fact]
    public async Task EszamanliDuplicateClaim_AyniAnahtarIkinciKaydiReddeder()
    {
        // ux_hareket_anahtar atomik claim'dir: ayni anahtarla iki eszamanli
        // yazimdan biri commit olur, digeri 23505 ile reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Func<StokHareketYazici, Task<StokHareket>> kabul = yazici =>
            yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 5, "ayni-anahtar");
        var sonuclar = await EszamanliYazAsync(dize, tenantBaglami, kabul, kabul);

        Assert.Equal(1, sonuclar.Count(s => s is null));
        var hata = Assert.Single(sonuclar.OfType<DbUpdateException>());
        Assert.Equal("23505", Assert.IsType<PostgresException>(hata.InnerException).SqlState);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.StokHareketler.CountAsync());
        Assert.Equal(5, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task EszamanliArtis_KayipGuncellemeUretmez()
    {
        // Ayni bakiye satirina iki eszamanli artis: kayip guncelleme
        // olmadan ikisi de yansir (INSERT..ON CONFLICT serilestirmesi).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluBakiyeVerAsync(dize, tenantBaglami, fikstur, 4);

        Func<StokHareketYazici, Task<StokHareket>> artis = yazici =>
            yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
                null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, 5,
                $"ekle-{Guid.CreateVersion7():N}");
        var sonuclar = await EszamanliYazAsync(dize, tenantBaglami, artis, artis);

        Assert.Equal(2, sonuclar.Count(s => s is null));

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(14, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(3, await oku.StokHareketler.CountAsync());
    }

    [Fact]
    public async Task EszamanliIlkCekim_OlmayanBakiyedeNegatifUretmez()
    {
        // Bakiye satiri yokken iki eszamanli cekim: UPDATE-first NOT
        // FOUND dali eksi insert'e duser; ck_bakiye_miktar ikisini de
        // reddeder — satir ve hareket kalmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Func<StokHareketYazici, Task<StokHareket>> iade = yazici =>
            yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedarikciyeBosIade,
                fikstur.DepoLokasyonId, StokDurumu.Bos, null, null, 5,
                $"iade-{Guid.CreateVersion7():N}");
        var sonuclar = await EszamanliYazAsync(dize, tenantBaglami, iade, iade);

        Assert.Equal(0, sonuclar.Count(s => s is null));
        Assert.All(sonuclar, hata =>
            Assert.Equal("23514", Assert.IsType<PostgresException>(hata!.InnerException).SqlState));

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.StokHareketler.CountAsync());
        Assert.Equal(0, await oku.StokBakiyeler.CountAsync());
    }

    [Fact]
    public async Task EszamanliKutupluTransfer_KilitSirasiylaDeadlockOlusmaz()
    {
        // Deterministik kanit: trigger'in iki anahtar islemi arasina
        // pg_sleep konmus kopyasi kilitleme penceresini acar. Anahtar
        // sirasiz islem (kaynak once) A->B ve B->A'da circular wait
        // uretirdi (40P01); sirali islemde B->A once A'ya dokunur ve
        // tek yonlu bekler — deadlock olusmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluBakiyeVerAsync(dize, tenantBaglami, fikstur, 10);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            await new StokHareketYazici(baglam).YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 4, "seed-arac");
        }

        await KomutCalistirAsync(dize, UykuluTriggerGovdesi);

        var sonuclar = await EszamanliYazAsync(dize, tenantBaglami,
            yazici => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
                fikstur.DepoLokasyonId, StokDurumu.Dolu,
                fikstur.AracLokasyonId, StokDurumu.Dolu, 2,
                $"ileri-{Guid.CreateVersion7():N}"),
            yazici => yazici.YazAsync(
                fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.AractanDepoya,
                fikstur.AracLokasyonId, StokDurumu.Dolu,
                fikstur.DepoLokasyonId, StokDurumu.Dolu, 2,
                $"geri-{Guid.CreateVersion7():N}"));

        Assert.All(sonuclar, hata => Assert.Null(hata));

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        // Toplam korunur: depo+arac dolu bakiyesi 10.
        var toplam =
            await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu) +
            await BakiyeAsync(oku, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu);
        Assert.Equal(10, toplam);
        // 2 seed hareketi + 2 eszamanli transfer.
        Assert.Equal(4, await oku.StokHareketler.CountAsync());
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokKilitSirasiSurumu);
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

    private static async Task DoluBakiyeVerAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur, int miktar)
    {
        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        await new StokHareketYazici(baglam).YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, miktar,
            $"seed-{Guid.CreateVersion7():N}");
    }

    // N paralel yazici ayni anda baslar (barrier); her cagri kendi
    // DbContext'inde kosar. null = basarili, aksi yakalanan hata.
    private static async Task<List<Exception?>> EszamanliYazAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        params Func<StokHareketYazici, Task<StokHareket>>[] islemler)
    {
        var adet = islemler.Length;
        var sonuclar = new Exception?[adet];
        var hazir = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var kalan = adet;
        var gorevler = Enumerable.Range(0, adet).Select(async i =>
        {
            try
            {
                await using var baglam = BaglamOlustur(dize, tenantBaglami);
                var yazici = new StokHareketYazici(baglam);
                if (Interlocked.Decrement(ref kalan) == 0)
                    hazir.SetResult();
                await hazir.Task.WaitAsync(TimeSpan.FromSeconds(30));
                await islemler[i](yazici);
            }
            catch (Exception hata)
            {
                sonuclar[i] = hata;
            }
        });
        await Task.WhenAll(gorevler);
        return [.. sonuclar];
    }

    private static async Task<int> BakiyeAsync(
        InventoryTenantVeritabaniBaglami baglam, Guid lokasyonId, Guid tupTuruId, StokDurumu durum) =>
        await baglam.StokBakiyeler
            .Where(b => b.LokasyonId == lokasyonId && b.TupTuruId == tupTuruId && b.StokDurumu == durum)
            .Select(b => (int?)b.Miktar)
            .SingleOrDefaultAsync() ?? 0;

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

    // trg_hareket_bakiye'nin kullandigi fonksiyonun iki anahtar islemi
    // arasina pg_sleep eklenmis kopyasi — migration'daki siralamayla
    // ayni govde; kilit penceresini acarak deadlock/kilit-sirasi
    // senaryolarini deterministik yapar. Yalniz bu testte kurulur.
    private const string UykuluTriggerGovdesi =
        "CREATE OR REPLACE FUNCTION tup.stok_bakiye_uygula() RETURNS trigger " +
        "LANGUAGE plpgsql AS $$ BEGIN " +
        "IF NEW.kaynak_lokasyon_id IS NOT NULL AND NEW.hedef_lokasyon_id IS NOT NULL AND " +
        "(NEW.hedef_lokasyon_id, NEW.hedef_durumu) < " +
        "(NEW.kaynak_lokasyon_id, NEW.kaynak_durumu) THEN " +
        "PERFORM tup.stok_bakiye_ekle(NEW.isletme_id, NEW.hedef_lokasyon_id, " +
        "NEW.tup_turu_id, NEW.hedef_durumu, NEW.miktar, NEW.olusturma_zamani); " +
        "PERFORM pg_sleep(0.4); " +
        "PERFORM tup.stok_bakiye_dus(NEW.isletme_id, NEW.kaynak_lokasyon_id, " +
        "NEW.tup_turu_id, NEW.kaynak_durumu, NEW.miktar, NEW.olusturma_zamani); " +
        "ELSE " +
        "IF NEW.kaynak_lokasyon_id IS NOT NULL THEN " +
        "PERFORM tup.stok_bakiye_dus(NEW.isletme_id, NEW.kaynak_lokasyon_id, " +
        "NEW.tup_turu_id, NEW.kaynak_durumu, NEW.miktar, NEW.olusturma_zamani); " +
        "END IF; " +
        "PERFORM pg_sleep(0.4); " +
        "IF NEW.hedef_lokasyon_id IS NOT NULL THEN " +
        "PERFORM tup.stok_bakiye_ekle(NEW.isletme_id, NEW.hedef_lokasyon_id, " +
        "NEW.tup_turu_id, NEW.hedef_durumu, NEW.miktar, NEW.olusturma_zamani); " +
        "END IF; " +
        "END IF; " +
        "RETURN NEW; END $$";
}
