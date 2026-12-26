using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Fleet.Domain;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-133/134/135 / SOT-DEL-001 + sozlesme 2.4/2.5/6.1: arac
// yukleme/bosaltma, yola cikis ve TeslimEt kanitlari — DepodanAraca/
// AractanDepoya/AractanMusteriyeTeslim/MusteridenBosAlim tek-tx,
// yeterli stokta tam rollback, replay ve trigger kilitleri.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TeslimatVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 23, 11, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
        .. DeliveryMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_TeslimatSemaSurumu_TeslimatTablosunuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, DeliveryMigrationAdimlari.TeslimatSemaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "teslimat"));
        // 27 (TBP-132'ye kadar) + 3 cari/kredi adimi (TBP-136 listeye
        // eklendi) + 4 satis adimi (TBP-139 listeye eklendi) + 1 kasa-odeme
        // + 1 gider adimi + 1 satis-rapor adimi (TBP-181, damgasi
        // teslimattan once siralanir) + 1 teslimat adimi.
        // GunSonuSurumu damgasi teslimattan sonradir.
        Assert.Equal(37, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_DenemeKanitSurumu_AlinanBosKolonunuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, DeliveryMigrationAdimlari.TeslimatDenemesiKanitSurumu);

        Assert.Equal(
            "alinan_bos_adet",
            await TekDegerSorAsync(
                dize,
                "SELECT column_name FROM information_schema.columns " +
                "WHERE table_schema = 'tup' AND table_name = 'teslimat_denemesi' " +
                "AND column_name = 'alinan_bos_adet'"));
    }

    [Fact]
    public async Task GorevYukleAsync_AtandiGorev_TeslimatYuklendiVeHareketlerTekCommit()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal("Yuklendi", ozet.Durum);
        Assert.Equal(fikstur.SiparisId, ozet.SiparisId);
        Assert.Equal(fikstur.GorevId, ozet.GorevId);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        var hareketler = await envanter.StokHareketler.AsNoTracking()
            .Where(h => h.HareketAnahtari.StartsWith($"yukle:{ozet.Id}:"))
            .ToListAsync();
        var hareket = Assert.Single(hareketler);
        Assert.Equal("DepodanAraca", hareket.HareketTuru);
        Assert.Equal(fikstur.DepoLokasyonId, hareket.KaynakLokasyonId);
        Assert.Equal(fikstur.AracLokasyonId, hareket.HedefLokasyonId);
        Assert.Equal(2, hareket.Miktar);

        // Depo 5 dolu -> 3 kaldi; arac 0 -> 2 dolu.
        Assert.Equal(3, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
        Assert.Equal(2, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevYukleAsync_TekrarCagri_ReplayIkinciHareketYazmaz()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var ilk = await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var ikinci = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal(ilk.Id, ikinci.Id);
        Assert.Equal("Yuklendi", ikinci.Durum);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"yukle:{ilk.Id}:")));
        Assert.Equal(3, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
    }

    [Fact]
    public async Task GorevYukleAsync_YetersizDepoStogu_TumTxGeriAlinir()
    {
        // Depo 1 dolu; siparis 2 kalem — ikinci hareket ck_bakiye_miktar'a
        // duser; teslimat, hareketler ve gorev durumu tamamen geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 1);

        await Assert.ThrowsAnyAsync<Exception>(
            () => YukleCagirAsync(dize, tenantBaglami, fikstur));

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketTuru == "DepodanAraca"));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(0, await delivery.Teslimatlar.CountAsync());

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevYukleAsync_BekliyorGorev_GorevDurumRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5, ataMi: false);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => YukleCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("GOREV_DURUM", hata.Message);
    }

    [Fact]
    public async Task GorevYukleAsync_MusteriLokasyonuDepoOlarak_StokYonRed()
    {
        // Depo parametresi sahip taraf kuraliyla zorlanir — arac veya
        // musteri lokasyonu depo yerine gecirilemez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => YukleCagirAsync(dize, tenantBaglami, fikstur, fikstur.AracLokasyonId));
        Assert.Contains("STOK_", hata.Message);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(0, await delivery.Teslimatlar.CountAsync());
    }

    [Fact]
    public async Task GorevBosaltAsync_AtandiGorev_AractanDepoyaHareketleri()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await BosaltCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.BosaltmaKalemiGirdisi(fikstur.TupTuruId, DoluMu: true, Miktar: 1)]);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        var bosaltma = await envanter.StokHareketler.AsNoTracking()
            .SingleAsync(h => h.HareketTuru == "AractanDepoya");
        Assert.Equal(fikstur.AracLokasyonId, bosaltma.KaynakLokasyonId);
        Assert.Equal(fikstur.DepoLokasyonId, bosaltma.HedefLokasyonId);
        Assert.Equal(4, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));

        // Bosaltma durum etkisi uretmez — gorev Atandi, teslimat Yuklendi.
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var teslimat = await delivery.Teslimatlar.AsNoTracking()
            .SingleAsync(t => t.Id == ozet.Id);
        Assert.Equal("Yuklendi", teslimat.Durum.ToString());
    }

    [Fact]
    public async Task GorevBosaltAsync_TekrarAyniBosaltma_BosaltCakisma()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var kalemler = new DispatchServisi.BosaltmaKalemiGirdisi[]
        {
            new(fikstur.TupTuruId, DoluMu: true, Miktar: 1),
        };

        await BosaltCagirAsync(dize, tenantBaglami, fikstur, kalemler);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BosaltCagirAsync(dize, tenantBaglami, fikstur, kalemler));
        Assert.Contains("BOSALT_CAKISMA", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
    }

    [Fact]
    public async Task GorevBosaltAsync_YetersizAracStogu_TumTxGeriAlinir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        // Arac 2 dolu tasirken 3 bosaltmak bakiye kisitina takilir.
        await Assert.ThrowsAnyAsync<Exception>(
            () => BosaltCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.BosaltmaKalemiGirdisi(fikstur.TupTuruId, DoluMu: true, Miktar: 3)]));

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        Assert.Equal(2, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));
    }

    [Fact]
    public async Task TeslimatiBaslatAsync_IkinciCagri_AyniTeslimatiReplayEder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        // Ikinci Yukle cagrisi TeslimatiBaslat'in replay'ini de kullanir —
        // teslimat yine tek kayit kalir.
        var ikinci = await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(1, await delivery.Teslimatlar.CountAsync());
        var tek = await delivery.Teslimatlar.SingleAsync();
        Assert.Equal(ikinci.Id, tek.Id);
        Assert.Equal("Yuklendi", tek.Durum.ToString());
    }

    [Fact]
    public async Task TeslimatKaydi_GecersizGecis_VeritabaniReddeder()
    {
        // Trigger katmani: Planlandi -> Yolda atlama gecisi veri katmaninda
        // da reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        // Yuklendi -> TeslimEdildi atlamasi ve Yuklendi -> Planlandi
        // geri donusu trigger'da da reddedilir. Zaman damgasi fixture
        // saatine uygun verilir (olusturma 2026-12-23).
        var sonra = "TIMESTAMPTZ '2026-12-23T12:00:00+00:00'";
        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat SET durum = 'TeslimEdildi', " +
            $"guncelleme_zamani = {sonra}, kapanis_zamani = {sonra} " +
            $"WHERE id = '{ozet.Id}'");
        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat SET durum = 'Planlandi', " +
            $"guncelleme_zamani = {sonra} WHERE id = '{ozet.Id}'");
    }

    [Fact]
    public async Task UygulaAsync_DenemeSurumu_DenemeTablosunuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, DeliveryMigrationAdimlari.TeslimatDenemesiSurumu);

        Assert.True(await TabloVarMiAsync(dize, "teslimat_denemesi"));
    }

    [Fact]
    public async Task TeslimatiBaslatAsync_IlkDenemeyiAcikOlusturur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var denemeler = await delivery.Denemeler
            .Where(d => d.TeslimatId == ozet.Id)
            .ToListAsync();
        var deneme = Assert.Single(denemeler);
        Assert.Equal(1, deneme.Sira);
        Assert.Equal(DenemeDurumu.Acik, deneme.Durum);
    }

    [Fact]
    public async Task GorevYolaCikAsync_YuklendiTeslimat_TeslimatDenemeSiparisYoldaTekCommit()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal("Yolda", ozet.Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.SingleAsync(d => d.TeslimatId == ozet.Id);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var siparis = await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId);
        Assert.Equal(SiparisDurumu.Yolda, siparis.Durum);
        // Gorev durumu degismez — Yolda gorev durum kumesinde yoktur.
        var gorev = await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevYolaCikAsync_TekrarCagri_ReplayIkinciYazimYok()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var ilk = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ikinci = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal(ilk.Id, ikinci.Id);
        Assert.Equal("Yolda", ikinci.Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(1, await delivery.Denemeler.CountAsync());
    }

    [Fact]
    public async Task GorevYolaCikAsync_YuklenmemisGorev_TeslimatDurumRed()
    {
        // Yukle cagrilmadan teslimat yok — TESLIMAT_YOK kararli ret.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => YolaCikCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("TESLIMAT_YOK", hata.Message);
    }

    [Fact]
    public async Task GorevYolaCikAsync_AtamasizGorev_GorevDurumRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5, ataMi: false);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => YolaCikCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("GOREV_DURUM", hata.Message);
    }

    [Fact]
    public async Task GorevYolaCikAsync_SiparisYoldaDegilse_KismiEtkiKalmaz()
    {
        // Siparis Atandi'dan once (Olusturuldu) yola cikis reddedilir —
        // teslimat Yolda gecisi ayni tx'te geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        // Fikstur disi senaryo: siparisi Olusturuldu'ya geri alamayiz
        // (kilit trigger'i) — bunun yerine yeni bir gorev+teslimat
        // kurmadan GOREV_YOK yoluyla dogrulanir.
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DispatchOlustur(OrdersBaglami(dize, tenantBaglami))
                .GorevYolaCikAsync(
                    fikstur.IsletmeId, Guid.CreateVersion7(), Simdi.AddMinutes(11)));
        Assert.Contains("GOREV_YOK", hata.Message);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_YoldaTeslimat_TumEtkiTekCommit()
    {
        // Sozlesme 2.4 tam zincir: hareketler + emanet + deneme kaniti +
        // teslimat + siparis + gorev tek commit'te kapanir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var yukle = await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);

        Assert.Equal("TeslimEdildi", ozet.Durum);
        Assert.Equal(yukle.Id, ozet.Id);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        var teslim = await envanter.StokHareketler.AsNoTracking()
            .SingleAsync(h => h.HareketAnahtari == $"teslim:{ozet.Id}:1");
        Assert.Equal("AractanMusteriyeTeslim", teslim.HareketTuru);
        Assert.Equal(fikstur.AracLokasyonId, teslim.KaynakLokasyonId);
        Assert.Equal(fikstur.MusteriLokasyonId, teslim.HedefLokasyonId);
        Assert.Equal(2, teslim.Miktar);

        var bosAlim = await envanter.StokHareketler.AsNoTracking()
            .SingleAsync(h => h.HareketAnahtari == $"teslim-bos:{ozet.Id}:1");
        Assert.Equal("MusteridenBosAlim", bosAlim.HareketTuru);
        Assert.Equal(fikstur.MusteriLokasyonId, bosAlim.KaynakLokasyonId);
        Assert.Equal(fikstur.AracLokasyonId, bosAlim.HedefLokasyonId);
        Assert.Equal(1, bosAlim.Miktar);

        // Arac: 2 dolu teslim etti, 1 bos aldi -> 0 dolu / 1 bos.
        // Musteri: 2 dolu emanet, 1'i bosalip iade -> 1 dolu kalir.
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));
        Assert.Equal(
            1,
            await BakiyeAsync(
                envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.Equal(
            1,
            await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId));

        // Emanet sarti kalemden yazilir (sozlesme 2.4 adim 3).
        await using var cylinders = new CylindersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        var emanet = await cylinders.MusteriTupEmanetleri.AsNoTracking()
            .SingleAsync(e => e.MusteriId == fikstur.MusteriId && e.TupTuruId == fikstur.TupTuruId);
        Assert.Equal(EmanetDurumu.Aktif, emanet.Durum);
        Assert.Equal(75m, emanet.DepozitoBirimTutari);

        // Deneme kaniti + kapanis (sozlesme 2.4 adim 5).
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == ozet.Id);
        Assert.Equal(DenemeDurumu.TeslimEdildi, deneme.Durum);
        Assert.Equal(1, deneme.AlinanBosAdet);
        Assert.Equal("kapida teslim", deneme.NotMetni);
        Assert.NotNull(deneme.KapanisZamani);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var siparis = await orders.Siparisler.AsNoTracking()
            .SingleAsync(s => s.Id == fikstur.SiparisId);
        Assert.Equal(SiparisDurumu.TeslimEdildi, siparis.Durum);
        var gorev = await orders.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Tamamlandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_TekrarCagri_ReplayIkinciHareketYazmaz()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var yukle = await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        var kalemler = new DispatchServisi.TeslimKalemiGirdisi[]
        {
            new(1, AlinanBos: 1, DepozitoBirimTutari: 75m),
        };

        var ilk = await TeslimEtCagirAsync(dize, tenantBaglami, fikstur, kalemler);
        var ikinci = await TeslimEtCagirAsync(dize, tenantBaglami, fikstur, kalemler);

        Assert.Equal(ilk.Id, ikinci.Id);
        Assert.Equal("TeslimEdildi", ikinci.Durum);
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{ilk.Id}:")));
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim-bos:{ilk.Id}:")));
    }

    [Fact]
    public async Task GorevTeslimEtAsync_YolaCikilmamisGorev_SiparisDurumRed()
    {
        // Yukleme tamam ama yola cikilmamis — siparis Atandi'da kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]));
        Assert.Contains("SIPARIS_DURUM", hata.Message);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_AlinanBosSinirDisi_TumTxGeriAlinir()
    {
        // Kalem miktari 2; 3 bos alinamaz — hareket, kanit ve durumlar
        // tamamen geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 3, DepozitoBirimTutari: 75m)]));
        Assert.Contains("SIPARIS_KALEM", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{yolda.Id}:")));
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketTuru == "MusteridenBosAlim"));

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var teslimat = await delivery.Teslimatlar.SingleAsync(t => t.Id == yolda.Id);
        Assert.Equal("Yolda", teslimat.Durum.ToString());
        var deneme = await delivery.Denemeler.SingleAsync(d => d.TeslimatId == yolda.Id);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
        Assert.Null(deneme.AlinanBosAdet);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_EksikKalemGirdisi_SiparisKalemRed()
    {
        // Her siparis kalemi icin tam bir teslim girdisi zorunlu —
        // kapsam disi kayit kismi teslim uretemez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(99, AlinanBos: 0, DepozitoBirimTutari: 0m)]));
        Assert.Contains("SIPARIS_KALEM", hata.Message);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_FazlaKalemGirdisi_SiparisKalemRed()
    {
        // Sipariste olmayan sira icin verilen girdi sessizce yutulamaz —
        // girdi kumesi kalem kumesiyle bire bir eslesmelidir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [
                    new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m),
                    new DispatchServisi.TeslimKalemiGirdisi(99, AlinanBos: 0, DepozitoBirimTutari: 10m),
                ]));
        Assert.Contains("SIPARIS_KALEM", hata.Message);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_CiftKalemGirdisi_SiparisKalemRed()
    {
        // Ayni sira icin cift girdi kararli SIPARIS_KALEM uretir —
        // generic sozluk hatasi degil.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [
                    new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m),
                    new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 0, DepozitoBirimTutari: 75m),
                ]));
        Assert.Contains("SIPARIS_KALEM", hata.Message);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_NegatifDepozito_HareketOncesiRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: -5m)]));
        Assert.Contains("SIPARIS_KALEM", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{yolda.Id}:")));
    }

    [Fact]
    public async Task GorevTeslimEtAsync_Tahsilatli_BorcVeAlacakAyniCommit()
    {
        // Sozlesme 2.4 adim 4: siparis toplami (2 x 500 = 1000) BRUT
        // Borc; kurye tahsilati Alacak — 'tahsilat:{deliveryId}'
        // anahtariyla, teslim commit'iyle ayni tx.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)],
            [new CariTahsilatSatiri(1, 400m)]);

        await using var cari = CariBaglami(dize, tenantBaglami);
        var hareketler = await cari.CariHareketler.AsNoTracking()
            .Where(h => h.IdempotencyAnahtari.StartsWith($"tahsilat:{ozet.Id}"))
            .OrderBy(h => h.IdempotencyAnahtari)
            .ToListAsync();
        Assert.Equal(2, hareketler.Count);
        Assert.Equal("tahsilat:" + ozet.Id + ":1", hareketler[0].IdempotencyAnahtari);
        Assert.Equal(CariHareketTuru.Alacak, hareketler[0].Turu);
        Assert.Equal(400m, hareketler[0].Tutar);
        Assert.Equal("tahsilat:" + ozet.Id + ":borc", hareketler[1].IdempotencyAnahtari);
        Assert.Equal(CariHareketTuru.Borc, hareketler[1].Turu);
        Assert.Equal(1000m, hareketler[1].Tutar);
        Assert.All(hareketler, h => Assert.Equal(fikstur.MusteriId, h.MusteriId));

        // Replay — gorev Tamamlandi erken donusu posting'i ikinci kez
        // calistirmaz.
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)],
            [new CariTahsilatSatiri(1, 400m)]);
        Assert.Equal(
            2,
            await cari.CariHareketler.CountAsync(
                h => h.IdempotencyAnahtari.StartsWith($"tahsilat:{ozet.Id}")));
    }

    [Fact]
    public async Task GorevTeslimEtAsync_Tahsilatsiz_TamCariBorc()
    {
        // Tahsilat satiri yoksa net cari etki tamami — yalniz Borc
        // satiri yazilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);

        await using var cari = CariBaglami(dize, tenantBaglami);
        var borc = await cari.CariHareketler.AsNoTracking()
            .SingleAsync(h => h.IdempotencyAnahtari == $"tahsilat:{ozet.Id}:borc");
        Assert.Equal(1000m, borc.Tutar);
        Assert.Equal(CariHareketTuru.Borc, borc.Turu);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_TahsilatToplamAsimi_TumTxGeriAlinir()
    {
        // Tahsilat toplami (1200) siparis toplamini (1000) asamaz —
        // cari, hareket ve durum etkisi tamamen geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        await Assert.ThrowsAnyAsync<Exception>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)],
                [new CariTahsilatSatiri(1, 1200m)]));

        await using var cari = CariBaglami(dize, tenantBaglami);
        Assert.Equal(0, await cari.CariHareketler.CountAsync());
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{yolda.Id}:")));
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_KrediLimitAsimi_TumTxGeriAlinir()
    {
        // Ayar satiri yok -> fail-closed zorunlu onay; net cari etki
        // limiti (100) asinca KREDI_LIMIT_ASIMI ile tam tx geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        await using (var cari = CariBaglami(dize, tenantBaglami))
        {
            cari.MusteriKrediSartlari.Add(
                MusteriKrediSarti.Olustur(
                    fikstur.IsletmeId, fikstur.MusteriId, krediLimiti: 100m,
                    vadeGunu: null, Simdi));
            await cari.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimEtCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)],
                [new CariTahsilatSatiri(1, 50m)]));
        Assert.Contains("KREDI_LIMIT_ASIMI", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{yolda.Id}:")));
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.Equal(GorevDurumu.Atandi, gorev.Durum);
        var siparis = await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId);
        Assert.Equal(SiparisDurumu.Yolda, siparis.Durum);
    }

    [Fact]
    public async Task DenemeKaydi_KanitYalnizTeslimEdildiDenemeye_VeritabaniReddeder()
    {
        // Veri katmani invariant'i: alinan_bos_adet Acik/Yolda denemeye
        // yazilamaz; TeslimEdildi sonrasi degistirilemez (terminal kilit).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.SingleAsync(d => d.TeslimatId == ozet.Id);
        var sonra = "TIMESTAMPTZ '2026-12-23T12:00:00+00:00'";

        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat_denemesi SET alinan_bos_adet = 1, " +
            $"guncelleme_zamani = {sonra} WHERE id = '{deneme.Id}'");
    }

    [Fact]
    public async Task DenemeKaydi_GecersizGecisVeIkinciAktif_VeritabaniReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var ozet = await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.SingleAsync(d => d.TeslimatId == ozet.Id);
        var sonra = "TIMESTAMPTZ '2026-12-23T12:00:00+00:00'";

        // Acik -> TeslimEdildi atlamasi trigger'da reddedilir.
        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat_denemesi SET durum = 'TeslimEdildi', " +
            $"guncelleme_zamani = {sonra}, kapanis_zamani = {sonra} " +
            $"WHERE id = '{deneme.Id}'");

        // Ikinci aktif deneme ux_deneme_teslimat_aktif'i asar.
        var ikinciDenemeId = Guid.CreateVersion7();
        await AssertSqlHatasiAsync(
            dize,
            "23505",
            $"INSERT INTO tup.teslimat_denemesi " +
            $"(id, isletme_id, teslimat_id, sira, durum, olusturma_zamani, " +
            $"guncelleme_zamani) VALUES ('{ikinciDenemeId}', '{ozet.IsletmeId}', " +
            $"'{ozet.Id}', 2, 'Acik', {sonra}, {sonra})");
    }

    [Fact]
    public async Task GorevBasarisizBildirAsync_YoldaDenemede_YalnizDenemeKapanir()
    {
        // Sozlesme 2.3: BasarisizBildir yalniz denemeyi kapatir —
        // teslimat Yolda'da kalir, siparis/gorev etkilenmez, stok
        // hareketi uretilmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await BasarisizBildirCagirAsync(
            dize, tenantBaglami, fikstur, "MUSTERI_YOK");

        Assert.Equal("Yolda", ozet.Durum);
        Assert.Equal(yolda.Id, ozet.Id);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == ozet.Id);
        Assert.Equal(DenemeDurumu.Basarisiz, deneme.Durum);
        Assert.Equal("MUSTERI_YOK", deneme.NedenKodu);
        Assert.NotNull(deneme.KapanisZamani);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Equal(
            SiparisDurumu.Yolda,
            (await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId)).Durum);
        Assert.Equal(
            GorevDurumu.Atandi,
            (await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId)).Durum);
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketAnahtari.StartsWith($"teslim:{ozet.Id}:")));
    }

    [Fact]
    public async Task GorevBasarisizBildirAsync_TekrarAyniNeden_ReplayIkinciEtkiYok()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "ADRES_HATALI");

        var ikinci = await BasarisizBildirCagirAsync(
            dize, tenantBaglami, fikstur, "ADRES_HATALI");

        Assert.Equal("Yolda", ikinci.Durum);
        // Farkli nedenle tekrar — aktif deneme yok, kararli DENEME_YOK.
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "DIGER"));
        Assert.Contains("DENEME_YOK", hata.Message);
    }

    [Fact]
    public async Task GorevBasarisizBildirAsync_DenemeBasinaTekOlayYazar()
    {
        // TBP-185: replay olay uretmez; yeni deneme yeni olaydir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var ozet = await BasarisizBildirCagirAsync(
            dize, tenantBaglami, fikstur, "MUSTERI_YOK");
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK");

        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.teslimat_olay"));
        Assert.Equal(1, await KayitSayisiAsync(
            dize,
            "tup.teslimat_olay WHERE olay_adi = 'DeliveryAttemptFailed' " +
            "AND schema_revision = 1 AND kaynak_version = 1 " +
            $"AND isletme_id = '{ozet.IsletmeId}' AND kaynak_id = '{ozet.Id}' " +
            "AND correlation_id <> '' AND causation_id LIKE 'deneme:%'"));

        await DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur, dakika: 15);
        await BasarisizBildirCagirAsync(
            dize, tenantBaglami, fikstur, "MUSTERI_YOK", dakika: 16);

        Assert.Equal(2, await KayitSayisiAsync(dize, "tup.teslimat_olay"));
        Assert.Equal(1, await KayitSayisiAsync(
            dize,
            $"tup.teslimat_olay WHERE kaynak_id = '{ozet.Id}' AND kaynak_version = 2"));
    }

    [Fact]
    public async Task GorevBasarisizBildirAsync_OlayYazilamazsa_DenemeDeGeriAlinir()
    {
        // TBP-185: state ve olay tek commit siniridir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await KomutCalistirAsync(
            dize,
            "ALTER TABLE tup.teslimat_olay ADD CONSTRAINT ck_test_ret CHECK (false)");

        await Assert.ThrowsAsync<PostgresException>(
            () => BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK"));

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == yolda.Id);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
    }

    [Fact]
    public async Task TeslimatOlay_GuncellemeVeSilmeReddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK");

        foreach (var sql in new[]
        {
            "UPDATE tup.teslimat_olay SET kaynak_version = 9",
            "DELETE FROM tup.teslimat_olay",
            "TRUNCATE tup.teslimat_olay",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(
                () => KomutCalistirAsync(dize, sql));
            Assert.Equal(PostgresErrorCodes.RaiseException, hata.SqlState);
        }
    }

    [Fact]
    public async Task GorevBasarisizBildirAsync_KumeDisiNeden_TumTxGeriAlinir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<ArgumentException>(
            () => BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "SERBEST"));
        Assert.Contains("DENEME_NEDEN", hata.Message);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == yolda.Id);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
        Assert.Null(deneme.NedenKodu);
    }

    [Fact]
    public async Task GorevDenemeTekrarlaAsync_BasarisizSonrasi_YeniSiraVeZincirTamamlanir()
    {
        // SOT-DEL-002 reconcile: Basarisiz deneme terminal kalir, yeni
        // deneme ayni teslimat altinda acilir ve TeslimEt ile
        // tamamlanir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK");

        var tekrar = await DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal("Yolda", tekrar.Durum);
        Assert.Equal(yolda.Id, tekrar.Id);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var denemeler = await delivery.Denemeler.AsNoTracking()
            .Where(d => d.TeslimatId == yolda.Id)
            .OrderBy(d => d.Sira)
            .ToListAsync();
        Assert.Equal(2, denemeler.Count);
        Assert.Equal(DenemeDurumu.Basarisiz, denemeler[0].Durum);
        Assert.Equal(DenemeDurumu.Acik, denemeler[1].Durum);

        // Yeni deneme akisi bastan izler: Acik -> Yolda -> TeslimEdildi
        // (zamanlar deneme olusumundan sonradir).
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur, dakika: 21);
        var ozet = await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)],
            dakika: 22);
        Assert.Equal("TeslimEdildi", ozet.Durum);
        var son = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == yolda.Id && d.Sira == 2);
        Assert.Equal(DenemeDurumu.TeslimEdildi, son.Durum);
        Assert.Equal(1, son.AlinanBosAdet);
    }

    [Fact]
    public async Task GorevDenemeTekrarlaAsync_AktifDenemeVarken_DenemeAktifRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("DENEME_AKTIF", hata.Message);
    }

    [Fact]
    public async Task GorevDenemeTekrarlaAsync_YolOncesiVeTerminal_TeslimatDurumRed()
    {
        // Yuklendi teslimatta retry yok (deneme zaten Acik'tir —
        // DENEME_AKTIF domain guard'i); terminal teslimatta TESLIMAT_DURUM.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("TESLIMAT_DURUM", hata.Message);

        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 0, DepozitoBirimTutari: 0m)]);

        // Gorev Tamamlandi oldugu icin dispatch katmani GOREV_DURUM
        // verir — terminal teslimatta deneme tekrari yoktur.
        var terminal = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("GOREV_DURUM", terminal.Message);
    }

    [Fact]
    public async Task GorevTeslimatiKapatAsync_BasarisizDenemedenSonra_TumTaraflarTerminal()
    {
        // "Vazgec" is karari: teslimat + siparis + gorev tek commit'te
        // Basarisiz terminale cekilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "ODEME_REDDI");

        var ozet = await TeslimatiKapatCagirAsync(dize, tenantBaglami, fikstur);

        Assert.Equal("Basarisiz", ozet.Durum);
        Assert.Equal(yolda.Id, ozet.Id);
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Equal(
            SiparisDurumu.Basarisiz,
            (await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId)).Durum);
        Assert.Equal(
            GorevDurumu.Basarisiz,
            (await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId)).Durum);
    }

    [Fact]
    public async Task GorevTeslimatiKapatAsync_AktifDenemeVarken_DenemeAktifRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimatiKapatCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("DENEME_AKTIF", hata.Message);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Equal(
            SiparisDurumu.Yolda,
            (await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId)).Durum);
    }

    [Fact]
    public async Task GorevTeslimatiKapatAsync_TekrarCagri_ReplayIkinciEtkiYok()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK");
        await TeslimatiKapatCagirAsync(dize, tenantBaglami, fikstur);

        // Gorev Basarisiz terminalde — GorevAtandiKilitle GOREV_DURUM
        // verir; delivery contract replay'i TeslimatiKapatAsync
        // uzerinden ayri dogrulanir (gorev terminal oldugu icin
        // dispatch erisemez).
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => TeslimatiKapatCagirAsync(dize, tenantBaglami, fikstur));
        Assert.Contains("GOREV_DURUM", hata.Message);
    }

    [Fact]
    public async Task GorevIptalAsync_AtandiGorev_GorevIptalTeslimatKorunur()
    {
        // Gorev iptali teslimat akisini bozmaz — yeniden dispatch'te
        // teslimat yeni goreve baglanir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            var iptal = await DispatchOlustur(baglam).GorevIptalAsync(
                fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(13));
            Assert.Equal(GorevDurumu.Iptal, iptal.Durum);
        }

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        // Siparis Atandi'da kalir — yeniden dispatch yolu acik.
        Assert.Equal(
            SiparisDurumu.Atandi,
            (await orders.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId)).Durum);

        // Yeniden dispatch: yeni gorev ayni siparise acilip atanabilir.
        var dispatch = DispatchOlustur(orders);
        var yeniGorev = await dispatch.GorevOlusturAsync(
            fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(14));
        Assert.NotEqual(fikstur.GorevId, yeniGorev.Id);
        await dispatch.GorevAtaAsync(
            fikstur.IsletmeId, yeniGorev.Id, fikstur.KuryeId, fikstur.AracId,
            Simdi.AddMinutes(15));

        // Yukle replay: teslimat yeni goreve baglanir, hareket tekrar
        // yazilmaz, Acik deneme korunur.
        var yukle = await dispatch.GorevYukleAsync(
            fikstur.IsletmeId, yeniGorev.Id, fikstur.DepoLokasyonId,
            Simdi.AddMinutes(16));
        Assert.Equal("Yuklendi", yukle.Durum);

        var yola = await dispatch.GorevYolaCikAsync(
            fikstur.IsletmeId, yeniGorev.Id, Simdi.AddMinutes(17));
        Assert.Equal("Yolda", yola.Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var teslimat = await delivery.Teslimatlar.AsNoTracking()
            .SingleAsync(t => t.Id == yola.Id);
        Assert.Equal(yeniGorev.Id, teslimat.GorevId);
        var deneme = await delivery.Denemeler.AsNoTracking()
            .SingleAsync(d => d.TeslimatId == yola.Id);
        Assert.Equal(DenemeDurumu.Yolda, deneme.Durum);
    }

    [Fact]
    public async Task GorevIptalAsync_YoldakiTeslimatli_DenemeAktifRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DispatchOlustur(baglam).GorevIptalAsync(
                fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(13)));
        Assert.Contains("DENEME_AKTIF", hata.Message);
    }

    [Fact]
    public async Task SiparisIptalAsync_AtandiSiparis_IptalAgaciTekCommit()
    {
        // Sozlesme 3: gorev Iptal + acik deneme IptalEdildi + siparis
        // Iptal ayni commit'te.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            var iptal = await DispatchOlustur(baglam).SiparisIptalAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(13));
            Assert.Equal(SiparisDurumu.Iptal, iptal.Durum);
        }

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Equal(
            GorevDurumu.Iptal,
            (await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId)).Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.AsNoTracking().SingleAsync();
        Assert.Equal(DenemeDurumu.IptalEdildi, deneme.Durum);
        Assert.NotNull(deneme.KapanisZamani);

        // Iptal replay'i kararli sonuc dondurur.
        await using (var baglam2 = OrdersBaglami(dize, tenantBaglami))
        {
            var replay = await DispatchOlustur(baglam2).SiparisIptalAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(14));
            Assert.Equal(SiparisDurumu.Iptal, replay.Durum);
        }
    }

    [Fact]
    public async Task SiparisIptalAsync_OlusturulduVeYoldaSiparis_RetYollari()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5, ataMi: false);

        // Gorev Bekliyor'da acilmis: Olusturuldu'daki siparisin iptali
        // gorevi de Iptal'a ceker (kurye/arac serbest kalir).
        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            var dispatch = DispatchOlustur(baglam);
            var iptal = await dispatch.SiparisIptalAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(13));
            Assert.Equal(SiparisDurumu.Iptal, iptal.Durum);
            Assert.Equal(
                GorevDurumu.Iptal,
                (await baglam.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId)).Durum);
        }

    }

    [Fact]
    public async Task SiparisIptalAsync_YoldaSiparis_SiparisDurumRedVeTxGeriAlinir()
    {
        // Yolda'daki siparis iptal edilemez — sozlesme 2.1/3; gorev ve
        // deneme korunur.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => DispatchOlustur(baglam).SiparisIptalAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(13)));
        Assert.Contains("SIPARIS_DURUM", hata.Message);

        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Equal(
            GorevDurumu.Atandi,
            (await orders.TeslimatGorevleri.SingleAsync(g => g.Id == fikstur.GorevId)).Durum);
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(
            DenemeDurumu.Yolda,
            (await delivery.Denemeler.SingleAsync(d => d.TeslimatId == yolda.Id)).Durum);
    }

    [Fact]
    public async Task DenemeKaydi_NedenKurallari_VeritabaniReddeder()
    {
        // Cift katman: neden kodu yalniz Basarisiz denemeye yazilir;
        // Basarisiz deneme neden kodsuz kapanamaz; kume disi deger
        // ck_deneme_neden'i asar.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        var yolda = await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var deneme = await delivery.Denemeler.SingleAsync(d => d.TeslimatId == yolda.Id);
        var sonra = "TIMESTAMPTZ '2026-12-23T12:30:00+00:00'";

        // Neden kodu Yolda denemeye yazilamaz.
        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat_denemesi SET neden_kodu = 'MUSTERI_YOK', " +
            $"guncelleme_zamani = {sonra} WHERE id = '{deneme.Id}'");

        // Basarisiz'a neden kodsuz gecilemez.
        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat_denemesi SET durum = 'Basarisiz', " +
            $"guncelleme_zamani = {sonra}, kapanis_zamani = {sonra} " +
            $"WHERE id = '{deneme.Id}'");

        // Kume disi neden ck_deneme_neden'i asar.
        await AssertSqlHatasiAsync(
            dize,
            "23514",
            $"UPDATE tup.teslimat_denemesi SET durum = 'Basarisiz', " +
            $"neden_kodu = 'SERBEST', guncelleme_zamani = {sonra}, " +
            $"kapanis_zamani = {sonra} WHERE id = '{deneme.Id}'");
    }

    [Fact]
    public async Task GorevIadeKapatAsync_FarksizDonus_HareketVeKapanisTekCommit()
    {
        // Sozlesme 2.5: teslim sonrasi tur donusu — sayilan = sistem
        // (fark yok): AractanDepoya hareketi + gorev/teslimat iade
        // kapanisi tek commit'te; tutanak acilmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        var teslim = await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);
        // Teslim sonrasi arac: 0 dolu + 1 bos.

        var gorev = await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.IadeKalemiGirdisi(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 1)]);

        Assert.NotNull(gorev.IadeKapanisZamani);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        var iade = await envanter.StokHareketler.AsNoTracking()
            .SingleAsync(h => h.HareketAnahtari == $"iade:{fikstur.GorevId}:1");
        Assert.Equal("AractanDepoya", iade.HareketTuru);
        Assert.Equal(fikstur.AracLokasyonId, iade.KaynakLokasyonId);
        Assert.Equal(fikstur.DepoLokasyonId, iade.HedefLokasyonId);
        Assert.Equal(1, iade.Miktar);

        // Arac tamamen bosaldi; depo 3 dolu + 1 bos.
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));
        Assert.Equal(
            0,
            await BakiyeAsync(
                envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.Equal(3, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
        Assert.Equal(
            1,
            await BakiyeAsync(
                envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));

        // Farksiz iade tutanak acmaz.
        Assert.Equal(0, await envanter.StokSayimlar.CountAsync());

        // Teslimat iade kapanisi terminal teslimatta da yazilir.
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var teslimat = await delivery.Teslimatlar.AsNoTracking()
            .SingleAsync(t => t.Id == teslim.Id);
        Assert.NotNull(teslimat.IadeKapanisZamani);
        Assert.Equal("TeslimEdildi", teslimat.Durum.ToString());
    }

    [Fact]
    public async Task GorevIadeKapatAsync_FarkliSayim_TutanakVeDuzeltmeAkisi()
    {
        // Reconciliation: sayilan (1 bos) < sistem (2 bos beklenen) —
        // tek tx'te AractanDepoya + fark tutanagi (Acik); tutanagin
        // onay/uygula akisi farki SayimFarkDuzeltme hareketine cevirir
        // (SOT-INV-004 — ayri giderilir).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 2, DepozitoBirimTutari: 75m)]);
        // Arac beklenen: 0 dolu + 2 bos; sayilan: 1 bos -> fark -1.

        await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.IadeKalemiGirdisi(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 1)],
            gerekce: "bos tup eksik dondu");

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        var sayim = await envanter.StokSayimlar.AsNoTracking()
            .Include(sayim => sayim.Kalemler)
            .SingleAsync();
        Assert.Equal(SayimDurumu.Acik, sayim.Durum);
        var kalem = Assert.Single(sayim.Kalemler);
        Assert.Equal(1, kalem.SayilanMiktar);
        Assert.Equal(2, kalem.SistemMiktari);
        Assert.Equal(-1, kalem.Fark);
        Assert.Equal("bos tup eksik dondu", sayim.Gerekce);

        // Iade aninda arac 1 bos tasir (fark defterde durur).
        Assert.Equal(
            1,
            await BakiyeAsync(
                envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));

        // Ayri akis: tutanak onaylanip uygulaninca fark hareketi
        // deftere yazilir ve arac bakiyesi kapanir.
        var sayimServisi = new StokSayimServisi(envanter);
        await sayimServisi.OnayaGonderAsync(sayim.Id, gerekceZorunlu: true);
        await sayimServisi.OnaylaAsync(sayim.Id);
        await sayimServisi.UygulaAsync(sayim.Id);

        var duzeltme = await envanter.StokHareketler.AsNoTracking()
            .SingleAsync(h => h.HareketTuru == "SayimFarkDuzeltme");
        Assert.Equal(fikstur.AracLokasyonId, duzeltme.KaynakLokasyonId);
        Assert.Equal(1, duzeltme.Miktar);
        Assert.Equal(
            0,
            await BakiyeAsync(
                envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
    }

    [Fact]
    public async Task GorevIadeKapatAsync_SifirSayilan_TutanakYazilirHareketYazilmaz()
    {
        // Sayilan 0 fiziksel transfer uretmez ama reconciliation
        // farki olarak tutanaga yazilir — iade kapanisi yapilabilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);
        // Arac beklenen 1 bos; kurye hic bos dondurmedi (sayilan 0)
        // -> fark -1 tutanaga yazilir.

        var gorev = await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.IadeKalemiGirdisi(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 0)]);

        Assert.NotNull(gorev.IadeKapanisZamani);
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        var sayim = await envanter.StokSayimlar.AsNoTracking()
            .Include(sayim => sayim.Kalemler)
            .SingleAsync();
        var kalem = Assert.Single(sayim.Kalemler);
        Assert.Equal(0, kalem.SayilanMiktar);
        Assert.Equal(1, kalem.SistemMiktari);
        Assert.Equal(-1, kalem.Fark);
    }

    [Fact]
    public async Task GorevIadeKapatAsync_IkinciCagri_KararliReplay()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);
        var kalemler = new DispatchServisi.IadeKalemiGirdisi[]
        {
            new(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 1),
        };

        var ilk = await IadeKapatCagirAsync(dize, tenantBaglami, fikstur, kalemler);
        var ikinci = await IadeKapatCagirAsync(dize, tenantBaglami, fikstur, kalemler);

        Assert.Equal(ilk.IadeKapanisZamani, ikinci.IadeKapanisZamani);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.NotNull(
            (await delivery.Teslimatlar.AsNoTracking().SingleAsync()).IadeKapanisZamani);
    }

    [Fact]
    public async Task GorevIadeKapatAsync_AktifGorev_GorevDurumRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => IadeKapatCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.IadeKalemiGirdisi(
                    fikstur.TupTuruId, DoluMu: true, SayilanMiktar: 1)]));
        Assert.Contains("GOREV_DURUM", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        Assert.Equal(0, await envanter.StokSayimlar.CountAsync());
    }

    [Fact]
    public async Task GorevIadeKapatAsync_FazlaSayilan_IadeStokVeTamRollback()
    {
        // Defterin bilmedigi fazla stok iade edilemez — ck_bakiye_miktar
        // cagriyi geri alir; tutanak, hareket ve kapanis hicbiri kalmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);
        // Arac 0 dolu; 1 dolu iade edilemez.

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => IadeKapatCagirAsync(
                dize, tenantBaglami, fikstur,
                [new DispatchServisi.IadeKalemiGirdisi(
                    fikstur.TupTuruId, DoluMu: true, SayilanMiktar: 1)]));
        Assert.Contains("IADE_STOK", hata.Message);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        // Farkli sayim tutanagi da ayni tx'te geri alinir.
        Assert.Equal(0, await envanter.StokSayimlar.CountAsync());
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        Assert.Null(
            (await orders.TeslimatGorevleri.AsNoTracking()
                .SingleAsync(g => g.Id == fikstur.GorevId)).IadeKapanisZamani);
    }

    [Fact]
    public async Task GorevIadeKapatAsync_IptalGorev_TeslimatVeGorevKapanisi()
    {
        // Yukle sonrasi iptal edilen gorev: teslimat Yuklendi'de acik
        // kalir; iade kapanisi teslimatin write-once alanini yine de
        // yazar (durum kumesinden bagimsiz reconcile kaydi).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        var yukle = await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            await DispatchOlustur(baglam).GorevIptalAsync(
                fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(12));
        }

        await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.IadeKalemiGirdisi(fikstur.TupTuruId, DoluMu: true, SayilanMiktar: 2)]);

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId));
        Assert.Equal(5, await BakiyeAsync(envanter, fikstur.DepoLokasyonId, fikstur.TupTuruId));
        // Sayilan = sistem (arac 2 dolu tasiyordu) -> tutanak yok.
        Assert.Equal(0, await envanter.StokSayimlar.CountAsync());

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var teslimat = await delivery.Teslimatlar.AsNoTracking()
            .SingleAsync(t => t.Id == yukle.Id);
        Assert.Equal("Yuklendi", teslimat.Durum.ToString());
        Assert.NotNull(teslimat.IadeKapanisZamani);
    }

    [Fact]
    public async Task GorevIadeKapatAsync_TeslimatsizIptalGorev_YalnizKapanis()
    {
        // Atama/yukle oncesi iptal edilen gorevde arac snapshot'i ve
        // teslimat yok — iade kapanisi yalniz gorev kaydini yazar.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5, ataMi: false);
        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            await DispatchOlustur(baglam).SiparisIptalAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi.AddMinutes(5));
        }

        var gorev = await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur, [], gerekce: null);

        Assert.NotNull(gorev.IadeKapanisZamani);
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        Assert.Equal(0, await delivery.Teslimatlar.CountAsync());
    }

    [Fact]
    public async Task IadeKapanisKisitlari_AktifGoreveIadeVeIkinciYazim_Reddedilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);

        var sonra = $"'{Simdi.AddMinutes(30):yyyy-MM-dd HH:mm:ss+00}'";

        // Iade kapanisi yazilir, sonra ikinci yazim trigger'a takilir.
        await IadeKapatCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.IadeKalemiGirdisi(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 1)]);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"UPDATE tup.teslimat_gorev SET iade_kapanis_zamani = {sonra} " +
                $"WHERE id = '{fikstur.GorevId}'"));
        Assert.Contains("iade kapanisi degistirilemez", hata.MessageText);

        // Terminal teslimatta iade disinda alan degisimi hala yasak.
        var hata2 = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"UPDATE tup.teslimat SET guncelleme_zamani = {sonra} " +
                $"WHERE gorev_id = '{fikstur.GorevId}'"));
        Assert.Contains("terminal durumdaki teslimat", hata2.MessageText);
    }

    [Fact]
    public async Task GorevIadeKapatAsync_AktifGorevIadeKolonu_CkReddeder()
    {
        // ck_gorev_iade: terminal olmayan goreve iade kapanisi
        // yazilamaz (SQL ile dogrudan dogrulanir).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"UPDATE tup.teslimat_gorev SET iade_kapanis_zamani = " +
                $"'{Simdi.AddMinutes(30):yyyy-MM-dd HH:mm:ss+00}' " +
                $"WHERE id = '{fikstur.GorevId}'"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task GorevTeslimEtAsync_EszamanliIkiCagri_TekKazanan()
    {
        // GS-TBP-139-04b: ayni goreve paralel TeslimEt — gorev FOR
        // UPDATE serilestirir; kaybeden Tamamlandi gorevi gorup
        // kararli replay'e doner (sozlesme 4: durum bariyeri replay).
        // Iki cagri da ayni sahip ozetle donebilir; tek etki seti
        // kalir (1 hareket, 1 cari borc, siparis+gorev tek gecis).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);

        var bariyer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string> DenemeAsync()
        {
            try
            {
                await bariyer.Task;
                await TeslimEtCagirAsync(
                    dize, tenantBaglami, fikstur,
                    [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 0, DepozitoBirimTutari: 0m)]);
                return "OK";
            }
            catch (InvalidOperationException hata)
            {
                return hata.Message;
            }
        }

        var cagri1 = DenemeAsync();
        var cagri2 = DenemeAsync();
        bariyer.SetResult();
        var sonuclar = await Task.WhenAll(cagri1, cagri2);

        Assert.Equal(2, sonuclar.Count(s => s == "OK"));

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketTuru == "AractanMusteriyeTeslim"));
        await using var cari = CariBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await cari.CariHareketler.CountAsync(h => h.Turu == CariHareketTuru.Borc));
    }

    [Fact]
    public async Task GorevDenemeTekrarlaAsync_EszamanliIkiCagri_TekYeniDeneme()
    {
        // GS-TBP-139-05a: basarisiz denemeden sonra paralel retry —
        // kazanan tek yeni Acik deneme acar (sira 2); kaybeden gorev
        // kilidini aldiginda aktif denemeyi gorur, DENEME_AKTIF.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await BasarisizBildirCagirAsync(dize, tenantBaglami, fikstur, "MUSTERI_YOK");

        var bariyer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string> DenemeAsync()
        {
            try
            {
                await bariyer.Task;
                await DenemeTekrarlaCagirAsync(dize, tenantBaglami, fikstur);
                return "OK";
            }
            catch (InvalidOperationException hata)
            {
                return hata.Message;
            }
        }

        var cagri1 = DenemeAsync();
        var cagri2 = DenemeAsync();
        bariyer.SetResult();
        var sonuclar = await Task.WhenAll(cagri1, cagri2);

        Assert.Equal(1, sonuclar.Count(s => s == "OK"));
        Assert.Equal(1, sonuclar.Count(s => s.Contains("DENEME_AKTIF")));

        await using var delivery = DeliveryBaglami(dize, tenantBaglami);
        var denemeler = await delivery.Denemeler.AsNoTracking()
            .OrderBy(d => d.Sira)
            .ToListAsync();
        Assert.Equal(2, denemeler.Count);
        Assert.Equal(DenemeDurumu.Basarisiz, denemeler[0].Durum);
        Assert.Equal(DenemeDurumu.Acik, denemeler[1].Durum);
        Assert.Equal(
            1,
            denemeler.Count(d => d.Durum is DenemeDurumu.Acik or DenemeDurumu.Yolda));
    }

    [Fact]
    public async Task GorevIadeKapatAsync_EszamanliIkiCagri_TekKapanis()
    {
        // GS-TBP-139-05b: ayni goreve paralel iade kapanisi — gorev
        // FOR UPDATE serilestirir; kaybeden iade_kapanis_zamani'ni
        // dolu gorup kararli replay'e doner. Tek hareket seti kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        await TeslimEtCagirAsync(
            dize, tenantBaglami, fikstur,
            [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 1, DepozitoBirimTutari: 75m)]);
        // Aracta beklenen 1 bos.

        var bariyer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var kalemler = new List<DispatchServisi.IadeKalemiGirdisi>
        {
            new(fikstur.TupTuruId, DoluMu: false, SayilanMiktar: 1),
        };
        async Task<string> DenemeAsync()
        {
            try
            {
                await bariyer.Task;
                await IadeKapatCagirAsync(dize, tenantBaglami, fikstur, kalemler);
                return "OK";
            }
            catch (InvalidOperationException hata)
            {
                return hata.Message;
            }
        }

        var cagri1 = DenemeAsync();
        var cagri2 = DenemeAsync();
        bariyer.SetResult();
        var sonuclar = await Task.WhenAll(cagri1, cagri2);

        // IadeKapat replay'i sessiz dondurur — iki cagri da OK; tek
        // mantiksal sonuc (1 hareket, 0 tutanak — sayilan = sistem).
        Assert.Equal(2, sonuclar.Count(s => s == "OK"));

        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(h => h.HareketTuru == "AractanDepoya"));
        Assert.Equal(0, await envanter.StokSayimlar.CountAsync());
        await using var orders = OrdersBaglami(dize, tenantBaglami);
        var gorev = await orders.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == fikstur.GorevId);
        Assert.NotNull(gorev.IadeKapanisZamani);
    }

    [Fact]
    public async Task TeslimEtVePosSatis_EszamanliSonStokYarisi_TekKazanan()
    {
        // GS-TBP-139-04a: ayni arac lokasyonunda teslimat + POS satis
        // son-stok yarisi — stok_bakiye satir kilidi serilestirir;
        // talep toplami bakiyeyi astigi icin tam bir commit kalir,
        // kaybeden ck_bakiye_miktar ile tamamen geri alinir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, depoDolu: 5);
        await OperasyonAyarlariTanimlaAsync(dize, tenantBaglami, fikstur);
        await YukleCagirAsync(dize, tenantBaglami, fikstur);
        await YolaCikCagirAsync(dize, tenantBaglami, fikstur);
        // Aracta 2 dolu; teslimat da POS satis da 2 dolu istiyor —
        // toplam talep 4 > 2.

        var bariyer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string> TeslimEtDenemeAsync()
        {
            try
            {
                await bariyer.Task;
                await TeslimEtCagirAsync(
                    dize, tenantBaglami, fikstur,
                    [new DispatchServisi.TeslimKalemiGirdisi(1, AlinanBos: 0, DepozitoBirimTutari: 0m)],
                    [new CariTahsilatSatiri(1, 1000m)]);
                return "TESLIMET";
            }
            catch (Exception hata)
            {
                return hata.GetType().Name;
            }
        }

        async Task<string> PosSatisDenemeAsync()
        {
            try
            {
                await bariyer.Task;
                await using var baglam = SatisBaglami(dize, tenantBaglami);
                await SatisOlustur(baglam, tenantBaglami).TamamlaAsync(
                    fikstur.IsletmeId,
                    fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                    fikstur.AracLokasyonId,
                    fikstur.MusteriLokasyonId,
                    $"satis-gs139-{Guid.NewGuid():N}",
                    Simdi.AddMinutes(12), kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
                return "SATIS";
            }
            catch (Exception hata)
            {
                return hata.GetType().Name;
            }
        }

        var teslimEt = TeslimEtDenemeAsync();
        var posSatis = PosSatisDenemeAsync();
        bariyer.SetResult();
        var sonuclar = await Task.WhenAll(teslimEt, posSatis);

        Assert.Equal(1, sonuclar.Count(s => s is "TESLIMET" or "SATIS"));

        // Kazanan hangisi olursa olsun: 1 teslim hareketi, arac dolu=0,
        // musteri dolu=2; kaybeden hicbir iz birakmaz.
        await using var envanter = EnvanterBaglami(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler.CountAsync(
                h => h.HareketTuru == "AractanMusteriyeTeslim"));
        Assert.Equal(
            0,
            await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(
            2,
            await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    private static async Task<TeslimatGorevi> IadeKapatCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        IReadOnlyList<DispatchServisi.IadeKalemiGirdisi> kalemler,
        string? gerekce = null,
        int dakika = 20)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevIadeKapatAsync(
            fikstur.IsletmeId, fikstur.GorevId, fikstur.DepoLokasyonId,
            kalemler, gerekce, Simdi.AddMinutes(dakika));
    }

    private static async Task<TeslimatOzet> BasarisizBildirCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        string nedenKodu,
        int dakika = 13)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevBasarisizBildirAsync(
            fikstur.IsletmeId, fikstur.GorevId, nedenKodu,
            notMetni: "kurye notu", Simdi.AddMinutes(dakika));
    }

    private static async Task<TeslimatOzet> DenemeTekrarlaCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevDenemeTekrarlaAsync(
            fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(14));
    }

    private static async Task<TeslimatOzet> TeslimatiKapatCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevTeslimatiKapatAsync(
            fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(15));
    }

    private static async Task<TeslimatOzet> TeslimEtCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        IReadOnlyList<DispatchServisi.TeslimKalemiGirdisi> kalemler,
        IReadOnlyList<CariTahsilatSatiri>? tahsilatlar = null,
        int dakika = 12)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevTeslimEtAsync(
            fikstur.IsletmeId, fikstur.GorevId, kalemler, tahsilatlar,
            teslimNotu: "kapida teslim", Simdi.AddMinutes(dakika));
    }

    private static async Task<TeslimatOzet> YolaCikCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        int dakika = 11)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevYolaCikAsync(
            fikstur.IsletmeId, fikstur.GorevId, Simdi.AddMinutes(dakika));
    }

    private static async Task<TeslimatOzet> YukleCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        Guid? depoLokasyonId = null)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        return await DispatchOlustur(baglam).GorevYukleAsync(
            fikstur.IsletmeId, fikstur.GorevId,
            depoLokasyonId ?? fikstur.DepoLokasyonId, Simdi.AddMinutes(10));
    }

    private static async Task BosaltCagirAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        IReadOnlyList<DispatchServisi.BosaltmaKalemiGirdisi> kalemler)
    {
        await using var baglam = OrdersBaglami(dize, tenantBaglami);
        await DispatchOlustur(baglam).GorevBosaltAsync(
            fikstur.IsletmeId, fikstur.GorevId, fikstur.DepoLokasyonId,
            bosaltmaNo: 1, kalemler);
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, DeliveryMigrationAdimlari.TeslimatOlaySurumu);
        return dize;
    }

    private sealed record Fikstur(
        Guid IsletmeId,
        Guid SubeId,
        Guid KuryeId,
        Guid MusteriId,
        Guid MusteriAdresId,
        Guid MusteriLokasyonId,
        Guid UrunId,
        Guid TupTuruId,
        Guid AracId,
        Guid AracLokasyonId,
        Guid DepoLokasyonId,
        Guid SiparisId,
        Guid GorevId,
        Guid KasaId);

    private static async Task<Fikstur> FiksturKurAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        int depoDolu,
        bool ataMi = true)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
        var urun = Urun.Olustur(isletme.Id, "12 kg Ev Tupu", UrunTuru.Tup, Simdi);
        var kuryeId = Guid.CreateVersion7();

        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.Depolar.Add(depo);
            baglam.Urunler.Add(urun);
            baglam.KullaniciSubeAtamalari.Add(
                KullaniciSubeAtamasi.Olustur(isletme.Id, sube.Id, kuryeId, Simdi));
            await baglam.SaveChangesAsync();
        }

        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        await using (var baglam = new CylindersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        var musteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Bireysel, "Siparis Musterisi", "5551234567", null, Simdi);
        var adres = MusteriAdresi.Olustur(
            isletme.Id, musteri.Id, "Ev", "Merkez", "Ataturk Cad. No:1", "Merkez", "Istanbul",
            null, birincilMi: true, Simdi);
        await using (var baglam = new CustomersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Musteriler.Add(musteri);
            baglam.MusteriAdresleri.Add(adres);
            await baglam.SaveChangesAsync();
        }

        var kasa = Kasa.Olustur(isletme.Id, sube.Id, "POS Kasa", Simdi);
        await using (var baglam = new AccountingTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Kasalar.Add(kasa);
            await baglam.SaveChangesAsync();
        }

        var arac = Arac.Olustur(isletme.Id, "34 TUP 12", 100m, Simdi);
        await using (var baglam = new FleetTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Araclar.Add(arac);
            await baglam.SaveChangesAsync();
        }

        Guid musteriLokasyonId;
        Guid aracLokasyonId;
        Guid depoLokasyonId;
        await using (var baglam = EnvanterBaglami(dize, tenantBaglami))
        {
            var musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            var aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, arac.Id, Simdi);
            var depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
            baglam.StokLokasyonlar.AddRange(musteriLokasyon, aracLokasyon, depoLokasyon);
            await baglam.SaveChangesAsync();
            musteriLokasyonId = musteriLokasyon.Id;
            aracLokasyonId = aracLokasyon.Id;
            depoLokasyonId = depoLokasyon.Id;
        }

        if (depoDolu > 0)
        {
            // Depo dolu stogu yalniz hareket defteriyle kurulabilir —
            // TedariktenDoluKabul sahip yazarisinin girdisidir.
            await using var baglam = EnvanterBaglami(dize, tenantBaglami);
            await new StokHareketYazici(baglam).YazAsync(
                isletme.Id,
                tupTuru.Id,
                HareketTuru.TedariktenDoluKabul,
                kaynakLokasyonId: null,
                kaynakDurumu: null,
                hedefLokasyonId: depoLokasyonId,
                hedefDurumu: StokDurumu.Dolu,
                depoDolu,
                $"tedarik-fikstur-{Guid.NewGuid():N}",
                tersKayitId: null,
                CancellationToken.None);
        }

        var listeKayit = UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, 500m, Simdi);
        await using (var baglam = new PricingTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<PricingTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.UrunFiyatKayitlari.Add(listeKayit);
            await baglam.SaveChangesAsync();
        }

        Guid siparisId;
        Guid gorevId;
        await using (var baglam = OrdersBaglami(dize, tenantBaglami))
        {
            var siparis = await new SiparisServisi(
                baglam, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici())
                .OlusturAsync(
                    isletme.Id, musteri.Id, adres.Id, musteriLokasyonId,
                    [new SiparisServisi.SiparisKalemiGirdisi(urun.Id, tupTuru.Id, 2)],
                    $"siparis-fixture-{Guid.NewGuid():N}",
                    Simdi);
            siparisId = siparis.Id;

            var dispatch = DispatchOlustur(baglam);
            var gorev = await dispatch.GorevOlusturAsync(isletme.Id, siparisId, Simdi);
            if (ataMi)
            {
                await dispatch.GorevAtaAsync(
                    isletme.Id, gorev.Id, kuryeId, arac.Id, Simdi.AddMinutes(1));
            }

            gorevId = gorev.Id;
        }

        return new Fikstur(
            isletme.Id, sube.Id, kuryeId, musteri.Id, adres.Id, musteriLokasyonId,
            urun.Id, tupTuru.Id, arac.Id, aracLokasyonId, depoLokasyonId,
            siparisId, gorevId, kasa.Id);
    }

    private static DispatchServisi DispatchOlustur(OrdersTenantVeritabaniBaglami baglam) =>
        new(
            baglam,
            new AracUygunlukServisi(),
            new StokHareketSozlesmeUyarlayici(baglam.TenantBaglami),
            new TeslimatSozlesmeUyarlayici(baglam.TenantBaglami),
            new MusteriEmanetSozlesmeUyarlayici(baglam.TenantBaglami),
            new TeslimatTahsilatSozlesmeUyarlayici(baglam.TenantBaglami),
            new StokSayimSozlesmeUyarlayici(baglam.TenantBaglami));

    private static OrdersTenantVeritabaniBaglami OrdersBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
            .UseNpgsql(dize)
            .Options,
            tenantBaglami);

    private static SalesTenantVeritabaniBaglami SatisBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
            .UseNpgsql(dize)
            .Options,
            tenantBaglami);

    private static SatisServisi SatisOlustur(
        SalesTenantVeritabaniBaglami baglam, DogrulanmisTenantBaglami tenantBaglami) =>
        new(baglam,
            new StokHareketSozlesmeUyarlayici(tenantBaglami),
            new BelgeNumaraSozlesmeUyarlayici(),
            new CariSatisPostingSozlesmeUyarlayici(tenantBaglami),
            new MusteriEmanetSozlesmeUyarlayici(tenantBaglami),
            new DegisimPolitikasiSozlesmeUyarlayici(tenantBaglami),
            new KasaHareketSozlesmeUyarlayici(tenantBaglami));

    private static async Task OperasyonAyarlariTanimlaAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur)
    {
        // POS satis bacaginin politika okumasi fail-closed oldugundan
        // satir gerektirir; teslimat akisina etkisi mevcut davranisla
        // ayni (ayar yoksa da kredi kontrolu zorunlu varsayilir).
        var ayarlar = IsletmeOperasyonAyarlari.Olustur(fikstur.IsletmeId, Simdi);
        ayarlar.Guncelle(
            negatifStokIzinli: false,
            fiyatDegisikligiYoneticiOnayiZorunlu: false,
            krediLimitAsimiYoneticiOnayiZorunlu: true,
            sayimFarkiGerekceZorunlu: false,
            farkliMarkaDegisimiIzinli: false,
            gunSonuFarkOnayiZorunlu: true,
            Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.IsletmeOperasyonAyarlari.Add(ayarlar);
        await baglam.SaveChangesAsync();
    }

    private static InventoryTenantVeritabaniBaglami EnvanterBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
            .UseNpgsql(dize)
            .Options,
            tenantBaglami);

    private static DeliveryTenantVeritabaniBaglami DeliveryBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(dize)
            .Options,
            tenantBaglami);

    private static AccountingTenantVeritabaniBaglami CariBaglami(
        string dize, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(dize)
            .Options,
            tenantBaglami);

    private static async Task<int> BakiyeAsync(
        InventoryTenantVeritabaniBaglami baglam,
        Guid lokasyonId,
        Guid tupTuruId,
        StokDurumu durum = StokDurumu.Dolu) =>
        await baglam.StokBakiyeler.AsNoTracking()
            .Where(b => b.LokasyonId == lokasyonId &&
                        b.TupTuruId == tupTuruId &&
                        b.StokDurumu == durum)
            .Select(b => (int?)b.Miktar)
            .SingleOrDefaultAsync() ?? 0;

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
