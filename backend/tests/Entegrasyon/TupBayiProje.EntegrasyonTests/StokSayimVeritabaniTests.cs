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

// TBP-110 / SOT-INV-004 / INV-STK-005: sayim is akisi — farklar yalniz
// onay sonrasi SayimFarkDuzeltme hareketleriyle ve tek transaction'da
// deftere yazilir; tutanak terminal durumlarda degisime kapali, kalem
// satirlari gonderim sonrasi dondurulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class StokSayimVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_StokSayimSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, InventoryMigrationAdimlari.StokSayimSurumu);

        Assert.True(await TabloVarMiAsync(dize, "stok_sayim"));
        Assert.True(await TabloVarMiAsync(dize, "stok_sayim_kalemi"));
        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 2 + Inventory 3.
        Assert.Equal(18, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Servis_FarkliSayim_OnayAkisiylaDuzeltmeHareketiYazar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluKabulAsync(dize, tenantBaglami, fikstur, 10);

        Guid sayimId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            // Fiziksel 8 dolu + 42 bos; sistem 10 dolu + 40 bos.
            var sayim = await servis.KaydetAsync(
                fikstur.IsletmeId,
                fikstur.DepoLokasyonId,
                [
                    new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10),
                    new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Bos, 42, 40),
                ],
                "Fiziksel sayim farki");
            sayimId = sayim.Id;
            Assert.Equal(SayimDurumu.Acik, sayim.Durum);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            await servis.OnayaGonderAsync(sayimId, gerekceZorunlu: true);
            Assert.Equal(
                SayimDurumu.OnayBekliyor,
                (await baglam.StokSayimlar.SingleAsync()).Durum);
            // Onaylanmadan uygulama reddedilir.
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => servis.UygulaAsync(sayimId));
            await servis.OnaylaAsync(sayimId);
            await servis.UygulaAsync(sayimId);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var sayimSon = await oku.StokSayimlar.SingleAsync();
        Assert.Equal(SayimDurumu.Uygulandi, sayimSon.Durum);
        Assert.NotNull(sayimSon.GondermeZamani);
        Assert.NotNull(sayimSon.OnayZamani);
        Assert.NotNull(sayimSon.UygulamaZamani);

        // Farklar hareket defterine SayimFarkDuzeltme turuyle yazildi.
        var hareketler = await oku.StokHareketler
            .Where(h => h.HareketTuru == nameof(HareketTuru.SayimFarkDuzeltme)
                && h.HareketAnahtari.StartsWith("sayim:"))
            .OrderBy(h => h.Miktar)
            .ToListAsync();
        Assert.Equal(2, hareketler.Count);
        var giris = hareketler.Single(h => h.HedefLokasyonId == fikstur.DepoLokasyonId);
        Assert.Equal(2, giris.Miktar);
        Assert.Equal(StokDurumu.Bos, giris.HedefDurumu);
        var cikis = hareketler.Single(h => h.KaynakLokasyonId == fikstur.DepoLokasyonId);
        Assert.Equal(2, cikis.Miktar);
        Assert.Equal(StokDurumu.Dolu, cikis.KaynakDurumu);
        Assert.All(hareketler, hareket =>
            Assert.StartsWith($"sayim:{sayimId:N}:", hareket.HareketAnahtari));

        // Projection: dolu 10 -> 8, bos 40 -> 42.
        Assert.Equal(8, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(42, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
    }

    [Fact]
    public async Task Servis_FarksizSayim_DogrudanUygulandiOlurHareketYazmaz()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluKabulAsync(dize, tenantBaglami, fikstur, 10);

        Guid sayimId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            var sayim = await servis.KaydetAsync(
                fikstur.IsletmeId,
                fikstur.DepoLokasyonId,
                [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 10, 10)],
                null);
            sayimId = sayim.Id;
            await servis.OnayaGonderAsync(sayimId, gerekceZorunlu: true);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(SayimDurumu.Uygulandi, (await oku.StokSayimlar.SingleAsync()).Durum);
        Assert.Equal(2, await oku.StokHareketler.CountAsync()); // yalniz fikstur hareketleri
    }

    [Fact]
    public async Task Servis_GerekceZorunluykenFarkliGerekcesizSayimiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = new StokSayimServisi(baglam);
        var sayim = await servis.KaydetAsync(
            fikstur.IsletmeId,
            fikstur.DepoLokasyonId,
            [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10)],
            null);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.OnayaGonderAsync(sayim.Id, gerekceZorunlu: true));
        Assert.Equal(SayimDurumu.Acik, (await baglam.StokSayimlar.SingleAsync()).Durum);
    }

    [Fact]
    public async Task Servis_BilinmeyenVeyaPasifLokasyonuReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = new StokSayimServisi(baglam);
        var kalemler = new[]
        {
            new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 1, 1),
        };

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KaydetAsync(fikstur.IsletmeId, Guid.CreateVersion7(), kalemler, null));
        // Baska isletmenin lokasyonu da reddedilir.
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => servis.KaydetAsync(Guid.CreateVersion7(), fikstur.DepoLokasyonId, kalemler, null));
    }

    [Fact]
    public async Task Servis_Uygula_BakiyeyiAsanFarklaTumEtkiyiGeriAlir()
    {
        // Ikinci kalemin dusumu bakiyeyi asiyor (sistem snapshot 20 ama
        // gercek bakiye 10) — trigger ck_bakiye_miktar'i kirar; ilk
        // kalemin etkisi ve tutanak guncellemesi ayni transaction'da
        // geri alinir (INV-STK-005).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluKabulAsync(dize, tenantBaglami, fikstur, 10);

        Guid sayimId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            var sayim = await servis.KaydetAsync(
                fikstur.IsletmeId,
                fikstur.DepoLokasyonId,
                [
                    new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 0, 20),
                    new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Bos, 42, 40),
                ],
                "Fark");
            sayimId = sayim.Id;
            await servis.OnayaGonderAsync(sayimId, gerekceZorunlu: true);
            await servis.OnaylaAsync(sayimId);

            await Assert.ThrowsAsync<DbUpdateException>(() => servis.UygulaAsync(sayimId));
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        // Rollback: ne hareket yazildi ne tutanak Uygulandi oldu.
        Assert.Equal(SayimDurumu.Onaylandi, (await oku.StokSayimlar.SingleAsync()).Durum);
        Assert.Equal(2, await oku.StokHareketler.CountAsync()); // yalniz fikstur
        Assert.Equal(10, await BakiyeAsync(oku, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task Servis_Uygula_TekrarCagriUygulanmisSayimiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluKabulAsync(dize, tenantBaglami, fikstur, 10);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = new StokSayimServisi(baglam);
        var sayim = await servis.KaydetAsync(
            fikstur.IsletmeId,
            fikstur.DepoLokasyonId,
            [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10)],
            "Fark");
        await servis.OnayaGonderAsync(sayim.Id, gerekceZorunlu: true);
        await servis.OnaylaAsync(sayim.Id);
        await servis.UygulaAsync(sayim.Id);

        // Durum makinesi ikinci uygulamayi engeller — double-apply
        // deterministik hareket anahtariyla da unique claim'e carpardi.
        await Assert.ThrowsAsync<InvalidOperationException>(() => servis.UygulaAsync(sayim.Id));
        Assert.Equal(
            3, await baglam.StokHareketler.CountAsync()); // fikstur + tek duzeltme
    }

    [Fact]
    public async Task DbKisitlari_SayimVeKalemTutarsizliklariniReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var sayimId = Guid.CreateVersion7();
        var eklenis =
            $"INSERT INTO tup.stok_sayim (id, isletme_id, lokasyon_id, durum, olusturma_zamani) " +
            $"VALUES ('{sayimId}', '{fikstur.IsletmeId}', '{fikstur.DepoLokasyonId}', " +
            "'Acik', now())";
        await KomutCalistirAsync(dize, eklenis);

        // Kapali durum kumesi disi deger.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.stok_sayim (id, isletme_id, lokasyon_id, durum, olusturma_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.DepoLokasyonId}', " +
            "'Bozuk', now())");
        // OnayBekliyor'da gonderme_zamani zorunlu.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.stok_sayim (id, isletme_id, lokasyon_id, durum, olusturma_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.DepoLokasyonId}', " +
            "'OnayBekliyor', now())");
        // Negatif sayilan ve fark tutarsizligi.
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Dolu', -1, 10, -11)");
        await AssertSqlHatasiAsync(dize, "23514",
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Dolu', 8, 10, -3)");
        // Baska isletmeye ait sayim icin kalem (bilesik FK).
        await AssertSqlHatasiAsync(dize, "23503",
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{Guid.CreateVersion7()}', '{fikstur.TupTuruId}', 'Dolu', 8, 10, -2)");
        // Ayni (tup turu, durum) icin ikinci satir — pk cakismasi.
        await KomutCalistirAsync(dize,
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Dolu', 8, 10, -2)");
        await AssertSqlHatasiAsync(dize, "23505",
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Dolu', 9, 10, -1)");
    }

    [Fact]
    public async Task DbTriggerlari_TerminalSayimiVeAcikOlmayanKalemiKilitler()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await DoluKabulAsync(dize, tenantBaglami, fikstur, 10);

        Guid sayimId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            var sayim = await servis.KaydetAsync(
                fikstur.IsletmeId,
                fikstur.DepoLokasyonId,
                [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10)],
                "Fark");
            sayimId = sayim.Id;
            await servis.OnayaGonderAsync(sayimId, gerekceZorunlu: true);
        }

        // Sayim Acik degilken kalem eklenemez.
        await AssertSqlHatasiAsync(dize, "P0001",
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, stok_durumu, " +
            "sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Bos', 1, 1, 0)");
        // Kalem satiri guncellenemez.
        await AssertSqlHatasiAsync(dize, "P0001",
            $"UPDATE tup.stok_sayim_kalemi SET sayilan_miktar = 9 WHERE sayim_id = '{sayimId}'");

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            await servis.OnaylaAsync(sayimId);
            await servis.UygulaAsync(sayimId);
        }

        // Terminal durumdaki tutanak degisime kapali ve silinemez.
        await AssertSqlHatasiAsync(dize, "P0001",
            $"UPDATE tup.stok_sayim SET gerekce = 'degisik' WHERE id = '{sayimId}'");
        await AssertSqlHatasiAsync(dize, "P0001",
            $"DELETE FROM tup.stok_sayim WHERE id = '{sayimId}'");
    }

    [Fact]
    public async Task Servis_IptalEdilenSayimUygulanamaz()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = new StokSayimServisi(baglam);
        var sayim = await servis.KaydetAsync(
            fikstur.IsletmeId,
            fikstur.DepoLokasyonId,
            [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10)],
            "Fark");
        await servis.IptalEtAsync(sayim.Id);

        Assert.Equal(SayimDurumu.Iptal, (await baglam.StokSayimlar.SingleAsync()).Durum);
        await Assert.ThrowsAsync<InvalidOperationException>(() => servis.UygulaAsync(sayim.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => servis.OnaylaAsync(sayim.Id));
    }

    [Fact]
    public async Task DbTriggerlari_KalemYazimi_SayimGecisiyleSerilestirilir()
    {
        // Kalem trigger'i sayim satirini FOR SHARE kilitler: eszamanli
        // sayim UPDATE'i kalem commit'ini bekler. Kilitsiz okuma
        // olsaydi UPDATE aninda commit'lenir, kalem satiri onaya
        // sunulmus icerigi sonradan degistirirdi.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid sayimId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = new StokSayimServisi(baglam);
            sayimId = (await servis.KaydetAsync(
                fikstur.IsletmeId,
                fikstur.DepoLokasyonId,
                [new SayimKalemiGirdisi(fikstur.TupTuruId, StokDurumu.Dolu, 8, 10)],
                "Fark")).Id;
        }

        // conn1: Acik sayima ikinci kalem — trigger FOR SHARE kilit alir,
        // transaction acik birakilir.
        await using var baglanti1 = new NpgsqlConnection(dize);
        await baglanti1.OpenAsync();
        var transaction = await baglanti1.BeginTransactionAsync();
        await using (var ekle = new NpgsqlCommand(
            "INSERT INTO tup.stok_sayim_kalemi (sayim_id, isletme_id, tup_turu_id, " +
            "stok_durumu, sayilan_miktar, sistem_miktari, fark) VALUES (" +
            $"'{sayimId}', '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 'Bos', 41, 40, 1)",
            baglanti1,
            transaction))
        {
            await ekle.ExecuteNonQueryAsync();
        }

        // conn2: sayimi OnayBekliyor'a gecirmeye calisir — FOR SHARE
        // kilidiyle bloklanir (statement_timeout ile kanitlanir).
        await using var baglanti2 = new NpgsqlConnection(dize);
        await baglanti2.OpenAsync();
        await using (var ayar = new NpgsqlCommand(
            "SET statement_timeout = '1500ms'", baglanti2))
        {
            await ayar.ExecuteNonQueryAsync();
        }

        var gecis =
            $"UPDATE tup.stok_sayim SET durum = 'OnayBekliyor', gonderme_zamani = now() " +
            $"WHERE id = '{sayimId}'";
        var hata = await Assert.ThrowsAsync<PostgresException>(async () =>
        {
            await using var guncelle = new NpgsqlCommand(gecis, baglanti2);
            await guncelle.ExecuteNonQueryAsync();
        });
        Assert.Equal("57014", hata.SqlState); // query_canceled — bloklandi

        // conn1 commit sonrasi gecis gerceklesir ve yeni kalem de
        // sayima dahil olur (hangi taraf once kilitlenirse o kazanir).
        await transaction.CommitAsync();
        await KomutCalistirAsync(dize, gecis);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(
            SayimDurumu.OnayBekliyor, (await oku.StokSayimlar.SingleAsync()).Durum);
        Assert.Equal(2, await oku.StokSayimKalemleri.CountAsync());
    }

    private static async Task DoluKabulAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur, int miktar)
    {
        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, miktar, "kabul-1");
        // Bos bakiye sozlukte tek taraflı dis kaynak turu olmadigindan
        // onceki sayim duzeltmesi kaydiyla kurulur.
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.SayimFarkDuzeltme,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Bos, 40, "bos-fikstur-1");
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
            .UygulaAsync(dize, InventoryMigrationAdimlari.StokSayimSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);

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

        StokLokasyon depoLokasyon;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
            baglam.StokLokasyonlar.Add(depoLokasyon);
            await baglam.SaveChangesAsync();
        }

        return new Fikstur(isletme.Id, tupTuru.Id, depoLokasyon.Id);
    }

    private sealed record Fikstur(Guid IsletmeId, Guid TupTuruId, Guid DepoLokasyonId);

    private static InventoryTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task AssertSqlHatasiAsync(string dize, string sqlState, string sql)
    {
        var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
        Assert.Equal(sqlState, hata.SqlState);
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
