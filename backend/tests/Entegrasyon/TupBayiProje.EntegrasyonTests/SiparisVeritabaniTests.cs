using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Pricing.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-131 / SOT-ORD-001..002 + sozlesme 6.1: telefonla hizli siparisin
// tek-tx orchestration'i — ORD belge no + kalemler + fiyat/lokasyon
// snapshot'i ayni commit sinirinda yasar; FIYAT_YOK'ta tek iz kalmaz.
// Idempotency: ayni anahtar + ayni istek replay, farkli istek conflict.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class SiparisVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_SiparisSemaSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, OrdersMigrationAdimlari.SiparisSemaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "siparis"));
        Assert.True(await TabloVarMiAsync(dize, "siparis_kalemi"));
        // TenantOps 8 + Customers 5 + Pricing 1 + Cylinders 4 +
        // Inventory 6 + Orders 1.
        Assert.Equal(25, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task OlusturAsync_UctanUca_BelgeKalemVeSnapshotYazar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid siparisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            var siparis = await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 2)],
                "siparis-tst-1",
                Simdi,
                siparisNotu: "Ogleden once birak");
            siparisId = siparis.Id;
            Assert.Equal(SiparisDurumu.Olusturuldu, siparis.Durum);
            Assert.Equal("ORD-2026-000001", siparis.BelgeNo);
            Assert.Equal(1000m, siparis.TahminiToplam);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var siparis = await baglam.Siparisler
                .Include(s => s.Kalemler)
                .SingleAsync(s => s.Id == siparisId);
            var kalem = Assert.Single(siparis.Kalemler);
            Assert.Equal(fikstur.UrunId, kalem.UrunId);
            Assert.Equal(fikstur.TupTuruId, kalem.TupTuruId);
            Assert.Equal(2, kalem.Miktar);
            Assert.Equal(500m, kalem.BirimFiyat);
            Assert.Equal(SiparisFiyatKaynakTuru.Liste, kalem.FiyatKaynakTuru);
            Assert.Equal(fikstur.ListeFiyatKaynakId, kalem.FiyatKaynakId);
            Assert.Equal(1000m, kalem.Tutar);
            Assert.Equal("Ogleden once birak", siparis.SiparisNotu);
            Assert.Equal(fikstur.MusteriAdresId, siparis.MusteriAdresId);
            Assert.Equal(fikstur.MusteriLokasyonId, siparis.MusteriLokasyonId);
        }
    }

    [Fact]
    public async Task OlusturAsync_MusteriOzelFiyat_ListeyiEzerVeSnapshotYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, musteriOzelFiyat: 420m);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = ServisOlustur(baglam);
        var siparis = await servis.OlusturAsync(
            fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
            fikstur.MusteriLokasyonId,
            [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 3)],
            "siparis-tst-ozel",
            Simdi);

        var kalem = Assert.Single(siparis.Kalemler);
        Assert.Equal(420m, kalem.BirimFiyat);
        Assert.Equal(SiparisFiyatKaynakTuru.MusteriOzel, kalem.FiyatKaynakTuru);
        Assert.Equal(fikstur.OzelFiyatKaynakId!.Value, kalem.FiyatKaynakId);
        Assert.Equal(1260m, siparis.TahminiToplam);
    }

    [Fact]
    public async Task OlusturAsync_AyniAnahtarAyniIstek_ReplayTekKayitDoner()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid ilkId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            var ilk = await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-replay",
                Simdi);
            ilkId = ilk.Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            var tekrar = await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-replay",
                Simdi);

            Assert.Equal(ilkId, tekrar.Id);
            Assert.Equal("ORD-2026-000001", tekrar.BelgeNo);
            Assert.Equal(1, await baglam.Siparisler.CountAsync());
            Assert.Equal(1, await baglam.SiparisKalemleri.CountAsync());
        }
    }

    [Fact]
    public async Task OlusturAsync_AyniAnahtarFarkliIstek_KararliConflict()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-conf",
                Simdi);
        }

        await using var baglam2 = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServisOlustur(baglam2).OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 5)],
                "siparis-tst-conf",
                Simdi));
        Assert.Contains("SIPARIS_IDEMPOTENCY_CONFLICT", hata.Message);
    }

    [Fact]
    public async Task OlusturAsync_FiyatYok_TekIzBirakmadanRollbackOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        // Fiyat kaydi olmayan ikinci urun — cozumleme ret vermeli.
        // Tup turunde olmali; Diger olsaydi SIPARIS_URUN erken reddederdi.
        var fiyatsizUrun = Urun.Olustur(fikstur.IsletmeId, "Fiyatsiz Urun", UrunTuru.Tup, Simdi);
        await using (var katalog = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            katalog.Urunler.Add(fiyatsizUrun);
            await katalog.SaveChangesAsync();
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                servis.OlusturAsync(
                    fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                    fikstur.MusteriLokasyonId,
                    [new SiparisServisi.SiparisKalemiGirdisi(fiyatsizUrun.Id, fikstur.TupTuruId, 1)],
                    "siparis-tst-fiyatsiz",
                    Simdi));
            Assert.Contains("FIYAT_YOK", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Siparisler.CountAsync());
        Assert.Equal(0, await oku.SiparisKalemleri.CountAsync());
        // Rollback'te belge sayaci geri alinir — sonraki siparis yine 000001 alir.
        var sayac = await TekDegerSorAsync(
            dize,
            "SELECT coalesce(max(son_sira), 0) FROM tup.belge_numara_sayaci " +
            "WHERE turu = 'ORD'");
        Assert.Equal("0", sayac);
    }

    [Fact]
    public async Task OlusturAsync_TupOlmayanUrunVeGecersizTur_KalemDogulamaRed()
    {
        // urun 'Diger' turunde veya tup_turu aktif degilse satir daha
        // yazilmadan reddedilir — belge sayaci da harcanmaz (codex P1/P2).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var digerUrun = Urun.Olustur(fikstur.IsletmeId, "Depozito Bedeli", UrunTuru.Diger, Simdi);
        await using (var katalog = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            katalog.Urunler.Add(digerUrun);
            await katalog.SaveChangesAsync();
        }

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = ServisOlustur(baglam);

        var urunHata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(digerUrun.Id, fikstur.TupTuruId, 1)],
                "siparis-tst-urun",
                Simdi));
        Assert.Contains("SIPARIS_URUN", urunHata.Message);

        var turHata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, Guid.CreateVersion7(), 1)],
                "siparis-tst-tur",
                Simdi));
        Assert.Contains("SIPARIS_TUP_TURU", turHata.Message);

        Assert.Equal(0, await baglam.Siparisler.CountAsync());
        var sayac = await TekDegerSorAsync(
            dize,
            "SELECT coalesce(max(son_sira), 0) FROM tup.belge_numara_sayaci " +
            "WHERE turu = 'ORD'");
        Assert.Equal("0", sayac);
    }

    [Fact]
    public async Task OlusturAsync_BaskaMusterininAdresi_SiparisAdresRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var baskaMusteri = await IkinciMusteriVeAdresAsync(dize, tenantBaglami, fikstur);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServisOlustur(baglam).OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, baskaMusteri.adresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-adres",
                Simdi));
        Assert.Contains("SIPARIS_ADRES", hata.Message);
        Assert.Equal(0, await baglam.Siparisler.CountAsync());
    }

    [Fact]
    public async Task OlusturAsync_BaskaMusterininLokasyonu_SiparisLokasyonRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var baskaMusteri = await IkinciMusteriVeAdresAsync(dize, tenantBaglami, fikstur);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ServisOlustur(baglam).OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                baskaMusteri.lokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-lok",
                Simdi));
        Assert.Contains("SIPARIS_LOKASYON", hata.Message);
        Assert.Equal(0, await baglam.Siparisler.CountAsync());
    }

    [Fact]
    public async Task OlusturAsync_SonradanKalemEkleme_VeritabaniReddeder()
    {
        // Kalem trigger'i: satirlar yalniz olusturma tx'inde yazilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid siparisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            var siparis = await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-kilit",
                Simdi);
            siparisId = siparis.Id;
        }

        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"INSERT INTO tup.siparis_kalemi (siparis_id, sira, isletme_id, urun_id, " +
            $"tup_turu_id, miktar, birim_fiyat, fiyat_kaynak_turu, fiyat_kaynak_id, tutar) " +
            $"VALUES ('{siparisId}', 2, '{fikstur.IsletmeId}', '{fikstur.UrunId}', " +
            $"'{fikstur.TupTuruId}', 1, 500, 'Liste', '{Guid.NewGuid()}', 500)");
    }

    [Fact]
    public async Task OlusturAsync_DurumGecisTriggeri_GecersizGecisiReddeder()
    {
        // Trigger katmani: Olusturuldu -> TeslimEdildi atlama gecisi
        // domain kadar veri katmaninda da reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid siparisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam);
            siparisId = (await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-gecis",
                Simdi)).Id;
        }

        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.siparis SET durum = 'TeslimEdildi', " +
            $"guncelleme_zamani = now(), kapanis_zamani = now() " +
            $"WHERE id = '{siparisId}'");
    }

    [Fact]
    public async Task OlusturAsync_EszamanliAyniAnahtar_TekKazananHerkesiReplayEder()
    {
        // Ayni anahtar + ayni payload, 4 paralel cagri: kazanan tek commit,
        // kaybedenler unique-violation catch'inden izlemesiz replay doner
        // — ghost Added entity veya kendi id'si sizmaz (codex P1).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var bariyer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<Guid> DenemeAsync()
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            var servis = ServisOlustur(baglam);
            await bariyer.Task;
            var siparis = await servis.OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                "siparis-tst-yaris",
                Simdi);
            return siparis.Id;
        }

        var gorevler = Enumerable.Range(0, 4).Select(_ => DenemeAsync()).ToList();
        bariyer.SetResult();
        var idler = await Task.WhenAll(gorevler);

        Assert.All(idler, id => Assert.Equal(idler[0], id));
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Siparisler.CountAsync());
        Assert.Equal(1, await oku.SiparisKalemleri.CountAsync());
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, TumAdimlar.MaxBy(a => a.SurumId)!.SurumId);
        return dize;
    }

    private sealed record Fikstur(
        Guid IsletmeId,
        Guid MusteriId,
        Guid MusteriAdresId,
        Guid MusteriLokasyonId,
        Guid UrunId,
        Guid TupTuruId,
        Guid ListeFiyatKaynakId,
        Guid? OzelFiyatKaynakId);

    private static async Task<Fikstur> FiksturKurAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        decimal listeFiyat = 500m,
        decimal? musteriOzelFiyat = null)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var urun = Urun.Olustur(isletme.Id, "12 kg Ev Tupu", UrunTuru.Tup, Simdi);
        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        var musteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Bireysel, "Siparis Musterisi", "5551234567", null, Simdi);
        var adres = MusteriAdresi.Olustur(
            isletme.Id, musteri.Id, "Ev", "Merkez", "Ataturk Cad. No:1", "Merkez", "Istanbul",
            null, birincilMi: true, Simdi);

        await using (var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Urunler.Add(urun);
            await baglam.SaveChangesAsync();
        }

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

        await using (var baglam = new CylindersTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.TupTurleri.Add(tupTuru);
            await baglam.SaveChangesAsync();
        }

        StokLokasyon musteriLokasyon;
        await using (var baglam = new InventoryTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            baglam.StokLokasyonlar.Add(musteriLokasyon);
            await baglam.SaveChangesAsync();
        }

        var listeKayit = UrunFiyatKaydi.Olustur(isletme.Id, urun.Id, listeFiyat, Simdi);
        MusteriOzelFiyatKaydi? ozelKayit = musteriOzelFiyat is null
            ? null
            : MusteriOzelFiyatKaydi.Olustur(
                isletme.Id, musteri.Id, urun.Id, musteriOzelFiyat.Value, Simdi);
        await using (var baglam = new PricingTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<PricingTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.UrunFiyatKayitlari.Add(listeKayit);
            if (ozelKayit is not null)
            {
                baglam.MusteriOzelFiyatKayitlari.Add(ozelKayit);
            }

            await baglam.SaveChangesAsync();
        }

        return new Fikstur(
            isletme.Id, musteri.Id, adres.Id, musteriLokasyon.Id,
            urun.Id, tupTuru.Id, listeKayit.Id, ozelKayit?.Id);
    }

    private static async Task<(Guid musteriId, Guid adresId, Guid lokasyonId)> IkinciMusteriVeAdresAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur)
    {
        var musteri = Musteri.Olustur(
            fikstur.IsletmeId, MusteriTuru.Ticari, "Ikinci Musteri", "5559876543", null, Simdi);
        var adres = MusteriAdresi.Olustur(
            fikstur.IsletmeId, musteri.Id, "Isyeri", null, "Sanayi Cad. No:5", null, null,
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

        Guid lokasyonId;
        await using (var baglam = new InventoryTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            var lokasyon = StokLokasyon.MusteriIcinOlustur(fikstur.IsletmeId, musteri.Id, Simdi);
            baglam.StokLokasyonlar.Add(lokasyon);
            await baglam.SaveChangesAsync();
            lokasyonId = lokasyon.Id;
        }

        return (musteri.Id, adres.Id, lokasyonId);
    }

    private static OrdersTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static SiparisServisi ServisOlustur(OrdersTenantVeritabaniBaglami baglam) =>
        new(baglam, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici());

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
