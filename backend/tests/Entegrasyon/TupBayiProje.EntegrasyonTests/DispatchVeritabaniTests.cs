using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Fleet.Domain;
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

// TBP-132 / SOT-ORD-002 + sozlesme 2.2/6.1: dispatch kuyrugu ve atama
// kanitlari — aktif-gorev unique claim, atama yarisi kararli
// ATAMA_CAKISMA, FILO_UYGUNSUZ ret kodlari ve gorev->siparis durum
// zincirinin ayni transaction'da yazilmasi.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class DispatchVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 23, 9, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_DispatchSemaSurumu_GorevVeAracTablolariniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, OrdersMigrationAdimlari.DispatchSemaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "arac"));
        Assert.True(await TabloVarMiAsync(dize, "teslimat_gorev"));
        // TenantOps 8 + Customers 5 + Pricing 1 + Cylinders 4 +
        // Inventory 6 + Fleet 1 + Orders 2.
        Assert.Equal(27, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task GorevOlusturAsync_OlusturulduSiparis_BekliyorGorevAcar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);

        Assert.Equal(GorevDurumu.Bekliyor, gorev.Durum);
        Assert.Equal(fikstur.SiparisId, gorev.SiparisId);
        Assert.Null(gorev.KuryeId);
        Assert.Null(gorev.AracId);
        Assert.Equal(1, await baglam.TeslimatGorevleri.CountAsync());
    }

    [Fact]
    public async Task GorevOlusturAsync_IkinciCagri_AktifGoreviReplayEder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var ilk = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
        var ikinci = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);

        Assert.Equal(ilk.Id, ikinci.Id);
        Assert.Equal(1, await baglam.TeslimatGorevleri.CountAsync());
    }

    [Fact]
    public async Task GorevOlusturAsync_OlmayanSiparis_SiparisYokRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DispatchOlustur(baglam).GorevOlusturAsync(
                fikstur.IsletmeId, Guid.CreateVersion7(), Simdi));
        Assert.Contains("SIPARIS_YOK", hata.Message);
    }

    [Fact]
    public async Task GorevAtaAsync_Gecerli_GorevVeSiparisAtandiTekCommit()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid gorevId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var dispatch = DispatchOlustur(baglam);
            var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
            gorevId = gorev.Id;

            var atanan = await dispatch.GorevAtaAsync(
                fikstur.IsletmeId, gorev.Id, fikstur.KuryeId, fikstur.AracId,
                Simdi.AddMinutes(5));

            Assert.Equal(GorevDurumu.Atandi, atanan.Durum);
            Assert.Equal(fikstur.KuryeId, atanan.KuryeId);
            Assert.Equal(fikstur.AracId, atanan.AracId);
            Assert.Equal(fikstur.AracLokasyonId, atanan.AracLokasyonId);
            // 2 kalem x 12 kg = 24 kg brut yuk snapshot'i.
            Assert.Equal(24m, atanan.GerekliKapasiteKg);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var siparis = await oku.Siparisler.SingleAsync(s => s.Id == fikstur.SiparisId);
        Assert.Equal(SiparisDurumu.Atandi, siparis.Durum);
        var kalici = await oku.TeslimatGorevleri.SingleAsync(g => g.Id == gorevId);
        Assert.Equal(GorevDurumu.Atandi, kalici.Durum);
        Assert.Equal(fikstur.AracLokasyonId, kalici.AracLokasyonId);
    }

    [Fact]
    public async Task GorevAtaAsync_AyniGirdiTekrar_ReplayTekAtama()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
        await dispatch.GorevAtaAsync(
            fikstur.IsletmeId, gorev.Id, fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(5));

        var tekrar = await dispatch.GorevAtaAsync(
            fikstur.IsletmeId, gorev.Id, fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(6));

        Assert.Equal(gorev.Id, tekrar.Id);
        Assert.Equal(GorevDurumu.Atandi, tekrar.Durum);
        Assert.Equal(1, await baglam.TeslimatGorevleri.CountAsync());
    }

    [Fact]
    public async Task GorevAtaAsync_PasifArac_FiloUygunuzRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracPasiflestirAsync(dize, tenantBaglami, fikstur.AracId);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev.Id,
                fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(5)));
        Assert.Contains("FILO_UYGUNSUZ", hata.Message);
        Assert.Contains("ARAC_PASIF", hata.Message);

        var kalici = await baglam.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == gorev.Id);
        Assert.Equal(GorevDurumu.Bekliyor, kalici.Durum);
        var siparis = await baglam.Siparisler.AsNoTracking()
            .SingleAsync(s => s.Id == fikstur.SiparisId);
        Assert.Equal(SiparisDurumu.Olusturuldu, siparis.Durum);
    }

    [Fact]
    public async Task GorevAtaAsync_YetersizKapasite_FiloUygunuzRed()
    {
        // 2 kalem x 12 kg = 24 kg gerekli; arac kapasitesi 10 kg.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, aracKapasiteKg: 10m);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev.Id,
                fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(5)));
        Assert.Contains("FILO_UYGUNSUZ", hata.Message);
        Assert.Contains("ARAC_KAPASITE_YETERSIZ", hata.Message);

        var kalici = await baglam.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == gorev.Id);
        Assert.Equal(GorevDurumu.Bekliyor, kalici.Durum);
    }

    [Fact]
    public async Task GorevAtaAsync_KuryeAtamasiz_FiloUygunuzRed()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev.Id,
                Guid.CreateVersion7(), fikstur.AracId, Simdi.AddMinutes(5)));
        Assert.Contains("FILO_UYGUNSUZ", hata.Message);
        Assert.Contains("KURYE_ATAMA_YOK", hata.Message);
    }

    [Fact]
    public async Task GorevAtaAsync_EszamanliFarkliKurye_TekKazananDigeriCakisma()
    {
        // Ayni goreve iki paralel atama: FOR UPDATE serilestirmesi sonrasi
        // kaybeden kararli ATAMA_CAKISMA alir; tam bir commit kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var ikinciKurye = await IkinciKuryeEkleAsync(dize, tenantBaglami, fikstur);

        Guid gorevId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            gorevId = (await DispatchOlustur(baglam)
                .GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi)).Id;
        }

        var bariyer = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string> DenemeAsync(Guid kuryeId)
        {
            try
            {
                await using var baglam = BaglamOlustur(dize, tenantBaglami);
                await bariyer.Task;
                await DispatchOlustur(baglam).GorevAtaAsync(
                    fikstur.IsletmeId, gorevId, kuryeId, fikstur.AracId, Simdi.AddMinutes(5));
                return "OK";
            }
            catch (InvalidOperationException hata)
            {
                return hata.Message;
            }
        }

        var gorevler = new[]
        {
            DenemeAsync(fikstur.KuryeId),
            DenemeAsync(ikinciKurye),
        };
        bariyer.SetResult();
        var sonuclar = await Task.WhenAll(gorevler);

        Assert.Equal(1, sonuclar.Count(s => s == "OK"));
        Assert.Equal(1, sonuclar.Count(s => s.Contains("ATAMA_CAKISMA")));

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kalici = await oku.TeslimatGorevleri.SingleAsync(g => g.Id == gorevId);
        Assert.Equal(GorevDurumu.Atandi, kalici.Durum);
    }

    [Fact]
    public async Task GorevOlusturAsync_EszamanliIkiCagri_TekAktifGorevReplay()
    {
        // GS-TBP-139-03d: ayni siparise paralel gorev acma — ikisi de
        // bos gorup insert dener; ux_gorev_siparis_aktif kaybedeni
        // yakalar, kazanan gorev replay edilir. Tek satir kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        var bariyer = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<TeslimatGorevi> DenemeAsync()
        {
            await bariyer.Task;
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await DispatchOlustur(baglam).GorevOlusturAsync(
                fikstur.IsletmeId, fikstur.SiparisId, Simdi);
        }

        var cagri1 = DenemeAsync();
        var cagri2 = DenemeAsync();
        bariyer.SetResult();
        var gorevler = await Task.WhenAll(cagri1, cagri2);

        Assert.Equal(gorevler[0].Id, gorevler[1].Id);
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(
            1,
            await oku.TeslimatGorevleri.CountAsync(g => g.SiparisId == fikstur.SiparisId));
    }

    [Fact]
    public async Task GorevAtaAsync_KuryeBaskaGorevde_AtamaCakisma()
    {
        // Ayni kurye ikinci bir aktif goreve atanamaz — ux_gorev_kurye_aktif.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var ikinciSiparis = await IkinciSiparisAcAsync(dize, tenantBaglami, fikstur);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev1 = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
        var gorev2 = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, ikinciSiparis, Simdi);
        await dispatch.GorevAtaAsync(
            fikstur.IsletmeId, gorev1.Id, fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(1));

        // Ayni arac da ayni kurye de bosta degil — ikinci atama reddedilir.
        var ikinciArac = await IkinciAracEkleAsync(dize, tenantBaglami, fikstur);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev2.Id,
                fikstur.KuryeId, ikinciArac, Simdi.AddMinutes(2)));
        Assert.Contains("ATAMA_CAKISMA", hata.Message);

        var kalici = await baglam.TeslimatGorevleri.AsNoTracking()
            .SingleAsync(g => g.Id == gorev2.Id);
        Assert.Equal(GorevDurumu.Bekliyor, kalici.Durum);
    }

    [Fact]
    public async Task GorevAtaAsync_AracBaskaGorevde_AtamaCakisma()
    {
        // Ayni arac ikinci bir aktif goreve atanamaz — ux_gorev_arac_aktif.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var ikinciSiparis = await IkinciSiparisAcAsync(dize, tenantBaglami, fikstur);
        var ikinciKurye = await IkinciKuryeEkleAsync(dize, tenantBaglami, fikstur);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var dispatch = DispatchOlustur(baglam);
        var gorev1 = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
        var gorev2 = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, ikinciSiparis, Simdi);
        await dispatch.GorevAtaAsync(
            fikstur.IsletmeId, gorev1.Id, fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(1));

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev2.Id,
                ikinciKurye, fikstur.AracId, Simdi.AddMinutes(2)));
        Assert.Contains("ATAMA_CAKISMA", hata.Message);
    }

    [Fact]
    public async Task GorevKaydi_TerminaldenDonus_VeritabaniReddeder()
    {
        // Trigger katmani: Atandi -> Bekliyor geri donus veri katmaninda
        // da reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid gorevId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var dispatch = DispatchOlustur(baglam);
            var gorev = await dispatch.GorevOlusturAsync(fikstur.IsletmeId, fikstur.SiparisId, Simdi);
            await dispatch.GorevAtaAsync(fikstur.IsletmeId, gorev.Id,
                fikstur.KuryeId, fikstur.AracId, Simdi.AddMinutes(1));
            gorevId = gorev.Id;
        }

        await AssertSqlHatasiAsync(
            dize,
            "P0001",
            $"UPDATE tup.teslimat_gorev SET durum = 'Bekliyor', " +
            $"guncelleme_zamani = now() WHERE id = '{gorevId}'");
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, OrdersMigrationAdimlari.GorevIadeKapanisSurumu);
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
        Guid SiparisId);

    private static async Task<Fikstur> FiksturKurAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        decimal aracKapasiteKg = 100m)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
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

        var arac = Arac.Olustur(isletme.Id, "34 TUP 12", aracKapasiteKg, Simdi);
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
        await using (var baglam = new InventoryTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            var musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            var aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, arac.Id, Simdi);
            baglam.StokLokasyonlar.Add(musteriLokasyon);
            baglam.StokLokasyonlar.Add(aracLokasyon);
            await baglam.SaveChangesAsync();
            musteriLokasyonId = musteriLokasyon.Id;
            aracLokasyonId = aracLokasyon.Id;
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
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var siparis = await new SiparisServisi(
                baglam, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici())
                .OlusturAsync(
                    isletme.Id, musteri.Id, adres.Id, musteriLokasyonId,
                    [new SiparisServisi.SiparisKalemiGirdisi(urun.Id, tupTuru.Id, 2)],
                    $"siparis-fixture-{Guid.NewGuid():N}",
                    Simdi);
            siparisId = siparis.Id;
        }

        return new Fikstur(
            isletme.Id, sube.Id, kuryeId, musteri.Id, adres.Id, musteriLokasyonId,
            urun.Id, tupTuru.Id, arac.Id, aracLokasyonId, siparisId);
    }

    private static async Task AracPasiflestirAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Guid aracId)
    {
        await using var baglam = new FleetTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        var arac = await baglam.Araclar.SingleAsync(a => a.Id == aracId);
        arac.Pasiflestir(Simdi.AddMinutes(1));
        await baglam.SaveChangesAsync();
    }

    private static async Task<Guid> IkinciAracEkleAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur)
    {
        var arac = Arac.Olustur(fikstur.IsletmeId, "34 TUP 34", 200m, Simdi);
        await using (var baglam = new FleetTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<FleetTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami))
        {
            baglam.Araclar.Add(arac);
            await baglam.SaveChangesAsync();
        }

        await using var envanter = new InventoryTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<InventoryTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        envanter.StokLokasyonlar.Add(
            StokLokasyon.AracIcinOlustur(fikstur.IsletmeId, arac.Id, Simdi));
        await envanter.SaveChangesAsync();
        return arac.Id;
    }

    private static async Task<Guid> IkinciKuryeEkleAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur)
    {
        var kuryeId = Guid.CreateVersion7();
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.KullaniciSubeAtamalari.Add(
            KullaniciSubeAtamasi.Olustur(fikstur.IsletmeId, fikstur.SubeId, kuryeId, Simdi));
        await baglam.SaveChangesAsync();
        return kuryeId;
    }

    private static async Task<Guid> IkinciSiparisAcAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur)
    {
        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var siparis = await new SiparisServisi(
            baglam, new FiyatCozumlemeServisi(), new BelgeNumaraSozlesmeUyarlayici())
            .OlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId, fikstur.MusteriAdresId,
                fikstur.MusteriLokasyonId,
                [new SiparisServisi.SiparisKalemiGirdisi(fikstur.UrunId, fikstur.TupTuruId, 1)],
                $"siparis-fixture-{Guid.NewGuid():N}",
                Simdi);
        return siparis.Id;
    }

    private static OrdersTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<OrdersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static DispatchServisi DispatchOlustur(OrdersTenantVeritabaniBaglami baglam) =>
        new(
            baglam,
            new AracUygunlukServisi(),
            new StokHareketSozlesmeUyarlayici(baglam.TenantBaglami),
            new TeslimatSozlesmeUyarlayici(baglam.TenantBaglami),
            new MusteriEmanetSozlesmeUyarlayici(baglam.TenantBaglami),
            new TeslimatTahsilatSozlesmeUyarlayici(baglam.TenantBaglami),
            new StokSayimSozlesmeUyarlayici(baglam.TenantBaglami));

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
