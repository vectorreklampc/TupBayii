using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Cylinders.Domain;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Inventory.Domain;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using TupBayiProje.Moduller.TenantOperations.Sozlesmeler;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-119 / SOT-SAL-001..002 / Satis-POS sozlesmesi 2.3-2.6: satis
// tamamlamanin tek-transaction orchestration'i — belge no, aggregate ve
// stok teslim hareketleri ayni commit sinirinda yasar; kismi commit
// gorunmez (yetersiz stokta hicbir iz kalmaz, sayac bile artmaz).
// Idempotency: ayni anahtar + ayni istek tek mantiksal sonuc; farkli
// istek kararli conflict.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class SatisVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 19, 14, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_SatisSemaSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, SalesMigrationAdimlari.SatisSemaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "satis"));
        Assert.True(await TabloVarMiAsync(dize, "satis_kalemi"));
        Assert.True(await TabloVarMiAsync(dize, "satis_odeme"));
        // TenantOps 8 + Customers 4 + Pricing 1 + Cylinders 4 +
        // Inventory 6 + Sales 1.
        Assert.Equal(24, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task TamamlaAsync_UctanUca_TekCommitteSatisBelgeVeTeslimYazar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 600m),
                 new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Cari, 400m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-tst-1",
                Simdi);
            satisId = satis.Id;
            Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
            Assert.Equal("SAT-2026-000001", satis.BelgeNo);
            Assert.Equal(1000m, satis.GenelToplam);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var satis = await baglam.Satislar
                .Include(s => s.Kalemler)
                .Include(s => s.Odemeler)
                .SingleAsync(s => s.Id == satisId);
            Assert.Single(satis.Kalemler);
            Assert.Equal(2, satis.Odemeler.Count);

            await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
            var hareket = await envanter.StokHareketler
                .SingleAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString());
            Assert.Equal($"satis:{satisId}:1", hareket.HareketAnahtari);
            Assert.Equal(2, hareket.Miktar);
            Assert.Equal(fikstur.AracLokasyonId, hareket.KaynakLokasyonId);
            Assert.Equal(fikstur.MusteriLokasyonId, hareket.HedefLokasyonId);
            Assert.Equal(StokDurumu.Dolu, hareket.KaynakDurumu);
            Assert.Equal(StokDurumu.Dolu, hareket.HedefDurumu);

            // Bakiye etkisi: arac 5 -> 3 dolu, musteri 0 -> 2 dolu.
            Assert.Equal(3, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
            Assert.Equal(2, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        }
    }

    [Fact]
    public async Task TamamlaAsync_YetersizStok_TekIzBirakmadanRollbackOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 2);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            // Aracta 2 dolu var; 5 satilmak isteniyor — ck_bakiye_miktar.
            await Assert.ThrowsAsync<DbUpdateException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId,
                    fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 5, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 2500m)],
                    fikstur.AracLokasyonId,
                    fikstur.MusteriLokasyonId,
                    "satis-tst-rb",
                    Simdi));
        }

        // Kismi commit yok: satis, kalem, odeme, hareket ve sayac izi
        // tamamen temiz.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
        Assert.Equal(0, await oku.SatisKalemleri.CountAsync());
        Assert.Equal(0, await oku.SatisOdemeleri.CountAsync());

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        Assert.Equal(2, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));

        // Belge sayaci da ayni tx'te — rollback'le artmadi (numara yanmaz).
        Assert.Equal("0", await TekDegerSorAsync(
            dize,
            $"SELECT coalesce(max(son_sira), 0) FROM tup.belge_numara_sayaci " +
            $"WHERE turu = 'SAT'"));
    }

    [Fact]
    public async Task TamamlaAsync_AyniAnahtarAyniIstek_MevcutSatisiReplayEder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 10);

        Satis birinci;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            birinci = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-idem", Simdi);
        }

        // Ayni anahtar + ayni istek: ikinci satis/hareket/sayac yazilmaz,
        // mevcut kayit replay edilir (INV-FIN-004).
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var ikinci = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-idem", Simdi);
            Assert.Equal(birinci.Id, ikinci.Id);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            1,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        // Belge sayaci tek artti.
        Assert.Equal("1", await TekDegerSorAsync(
            dize,
            "SELECT son_sira FROM tup.belge_numara_sayaci WHERE turu = 'SAT'"));
    }

    [Fact]
    public async Task TamamlaAsync_AyniAnahtarFarkliIstek_KararliConflictVerir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 10);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-conf", Simdi);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 3, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-conf", Simdi));
            Assert.Contains("SATIS_IDEMPOTENCY_CONFLICT", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_EszamanliAyniAnahtar_KaybedenKazananiReplayEder()
    {
        // Unique-violation recovery yolu: kazanan satiri commitlenmemis
        // tx'de yazar; kaybeden servisin INSERT'i unique index'te
        // bloklanir, commit sonrasi 23505 alir ve rollback'lu tx uzerinden
        // sorgulamadan kazanan kaydi replay eder.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 10);

        var kazananId = Guid.CreateVersion7();
        const string anahtar = "satis-tst-race";
        var istekOzeti = IstekOzetiUret(
            fikstur.MusteriId, fikstur.TupTuruId, 2, 0, 500m, "Nakit", 1000m);

        await using var baglanti1 = new NpgsqlConnection(dize);
        await baglanti1.OpenAsync();
        await using var islem1 = await baglanti1.BeginTransactionAsync();
        // Kazanan kayit gercek akistaki gibi kurulur: Taslak insert,
        // ardindan ayni tx'de Tamamlandi gecisi (dogrudan Tamamlandi
        // insert kanonik-giris trigger'ina takilir).
        await using (var komut = new NpgsqlCommand(
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, " +
            "genel_toplam, idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{kazananId}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            $"'Taslak', 1000, '{anahtar}', '{istekOzeti}', now()); " +
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, " +
            "miktar, bos_iade_miktari, birim_fiyat, tutar) VALUES (" +
            $"'{kazananId}', 1, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', " +
            "2, 0, 500, 1000); " +
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, " +
            $"tutar) VALUES ('{kazananId}', 1, '{fikstur.IsletmeId}', 'Nakit', 1000); " +
            $"UPDATE tup.satis SET durum = 'Tamamlandi', " +
            $"belge_no = 'SAT-2026-000001', tamamlanma_zamani = now() " +
            $"WHERE id = '{kazananId}'",
            baglanti1, islem1))
        {
            await komut.ExecuteNonQueryAsync();
        }

        // Kaybeden servis cagrisi — INSERT'i kazananin tx'i commit'leyene
        // kadar bloklanir.
        Satis? replayed = null;
        var servisGorevi = Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            var servis = ServisOlustur(baglam, tenantBaglami);
            replayed = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                anahtar, Simdi);
        });

        // Kaybeden unique claim'de bloklanana dek bekle, sonra kazanani
        // commit'le — kaybeden 23505 + recovery yoluna gider.
        await KilitBekleyicisiGorAsync(dize);
        await islem1.CommitAsync();
        await servisGorevi;

        Assert.NotNull(replayed);
        Assert.Equal(kazananId, replayed.Id);
        Assert.Equal(SatisDurumu.Tamamlandi, replayed.Durum);

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        // Kaybeden orchestration'a hic girmedi — belge sayaci artmadi.
        Assert.Equal("0", await TekDegerSorAsync(
            dize,
            "SELECT coalesce(max(son_sira), 0) FROM tup.belge_numara_sayaci WHERE turu = 'SAT'"));
    }

    // SatisServisi.IstekOzetiHesapla formatini birebir uretir — istemci
    // tarafi ozet formati sirkuler degil, disaridan dogrulanabilir olmali.
    private static string IstekOzetiUret(
        Guid? musteriId,
        Guid tupTuruId,
        int miktar,
        int bosIade,
        decimal fiyat,
        string odemeTuru,
        decimal tutar)
    {
        var duz = new StringBuilder();
        duz.Append(musteriId?.ToString("D") ?? "-");
        duz.Append('|').Append(tupTuruId.ToString("D")).Append(':').Append(miktar)
            .Append(':').Append(bosIade)
            .Append(':').Append(fiyat.ToString(CultureInfo.InvariantCulture));
        duz.Append("||");
        duz.Append('|').Append(odemeTuru)
            .Append(':').Append(tutar.ToString(CultureInfo.InvariantCulture));
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(duz.ToString())));
    }

    // Baska bir oturumun transactionid/speculative kilit beklemede
    // oldugunu pg_stat_activity uzerinden dogrular.
    private static async Task KilitBekleyicisiGorAsync(string dize)
    {
        for (var deneme = 0; deneme < 150; deneme++)
        {
            var sayi = await TekDegerSorAsync(
                dize,
                "SELECT count(*) FROM pg_stat_activity " +
                "WHERE datname = current_database() AND wait_event_type = 'Lock' " +
                "AND wait_event IN ('transactionid', 'speculative')");
            if (sayi != "0")
            {
                return;
            }

            await Task.Delay(100);
        }

        throw new InvalidOperationException(
            "Kaybeden claim bloklanmasi gozlemlenemedi.");
    }

    [Fact]
    public async Task TaslakYolu_OlusturVeTamamla_AyniSonucuUretir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var taslak = await servis.TaslakOlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 980m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 980m)],
                "satis-tst-taslak", Simdi);
            satisId = taslak.Id;
            Assert.Equal(SatisDurumu.Taslak, taslak.Durum);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TaslagiTamamlaAsync(
                satisId, fikstur.AracLokasyonId, fikstur.MusteriLokasyonId, Simdi);
            Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
            Assert.Equal("SAT-2026-000001", satis.BelgeNo);
        }

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));

        // Ikinci tamamlama denemesi durum kapisinda reddedilir.
        await using var baglam2 = BaglamOlustur(dize, tenantBaglami);
        var servis2 = ServisOlustur(baglam2, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await servis2.TaslagiTamamlaAsync(
                satisId, fikstur.AracLokasyonId, fikstur.MusteriLokasyonId, Simdi));
        Assert.Contains("SATIS_DURUM", hata.Message);
    }

    [Fact]
    public async Task Kisitlar_SatisDisiplininiDbDerinligindeZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satisId = (await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 980m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 980m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-db", Simdi)).Id;
        }

        // Dogrudan Tamamlandi insert reddedilir (tek kanonik giris Taslak).
        await AssertSqlHatasiAsync(
            dize, "P0001",
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{Guid.CreateVersion7()}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', " +
            "'Tamamlandi', 100, 'x-1', 'ozet', now())");

        // Satis silinemez.
        await AssertSqlHatasiAsync(
            dize, "P0001", $"DELETE FROM tup.satis WHERE id = '{satisId}'");

        // Tamamlandi -> Taslak geri gecisi reddedilir.
        await AssertSqlHatasiAsync(
            dize, "P0001",
            $"UPDATE tup.satis SET durum = 'Taslak' WHERE id = '{satisId}'");

        // Tamamlanmis satisa kalem eklenemez.
        await AssertSqlHatasiAsync(
            dize, "P0001",
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar) VALUES (" +
            $"'{satisId}', 9, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 1, 0, 5, 5)");

        // Tamamlanmis satisa odeme satiri eklenemez.
        await AssertSqlHatasiAsync(
            dize, "P0001",
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, tutar) " +
            $"VALUES ('{satisId}', 9, '{fikstur.IsletmeId}', 'Nakit', 5)");
    }

    [Fact]
    public async Task Kisitlar_TamamlanmaGecisindeTutarlilikZorlanir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        var isletmeId = fikstur.IsletmeId;

        // Ham SQL ile tutarsiz Taslak kur (odeme toplami 10 < toplam 100)
        // ve Tamamlandi gecisini dene — trigger reddetmeli.
        var satisId = Guid.CreateVersion7();
        var anahtar = "satis-tst-trig";
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{satisId}', '{isletmeId}', '{fikstur.MusteriId}', 'Taslak', 100, " +
            $"'{anahtar}', 'ozet', now()); " +
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar) VALUES (" +
            $"'{satisId}', 1, '{isletmeId}', '{fikstur.TupTuruId}', 1, 0, 100, 100); " +
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, tutar) " +
            $"VALUES ('{satisId}', 1, '{isletmeId}', 'Nakit', 10)");

        await AssertSqlHatasiAsync(
            dize, "P0001",
            $"UPDATE tup.satis SET durum = 'Tamamlandi', belge_no = 'SAT-2026-000001', " +
            $"tamamlanma_zamani = now() WHERE id = '{satisId}'");

        // Cari satir musterisiz Tamamlandi gecisini de trigger reddeder.
        var cariSatisId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{cariSatisId}', '{isletmeId}', NULL, 'Taslak', 100, 'c-1', 'ozet', now()); " +
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar) VALUES (" +
            $"'{cariSatisId}', 1, '{isletmeId}', '{fikstur.TupTuruId}', 1, 0, 100, 100); " +
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, tutar) " +
            $"VALUES ('{cariSatisId}', 1, '{isletmeId}', 'Cari', 100)");

        await AssertSqlHatasiAsync(
            dize, "P0001",
            $"UPDATE tup.satis SET durum = 'Tamamlandi', belge_no = 'SAT-2026-000002', " +
            $"tamamlanma_zamani = now() WHERE id = '{cariSatisId}'");
    }

    private static SatisServisi ServisOlustur(
        SalesTenantVeritabaniBaglami baglam, DogrulanmisTenantBaglami tenantBaglami) =>
        new(baglam,
            new StokHareketSozlesmeUyarlayici(tenantBaglami),
            new BelgeNumaraSozlesmeUyarlayici());

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, SalesMigrationAdimlari.SatisSemaSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var depo = Depo.Olustur(isletme.Id, null, "Ana Depo", DepoTuru.AnaDepo, Simdi);
        var tupTuru = TupTuru.Olustur(isletme.Id, "12 kg Ev Tupu", "Aygaz", 12m, Simdi);
        var musteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Bireysel, "Satis Musterisi", null, null, Simdi);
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
        await using (var baglam = EnvanterBaglamiOlustur(dize, tenantBaglami))
        {
            depoLokasyon = StokLokasyon.DepoIcinOlustur(isletme.Id, depo.Id, Simdi);
            aracLokasyon = StokLokasyon.AracIcinOlustur(isletme.Id, aracId, Simdi);
            musteriLokasyon = StokLokasyon.MusteriIcinOlustur(isletme.Id, musteri.Id, Simdi);
            baglam.StokLokasyonlar.AddRange(depoLokasyon, aracLokasyon, musteriLokasyon);
            await baglam.SaveChangesAsync();
        }

        return new Fikstur(
            isletme.Id, musteri.Id, tupTuru.Id,
            depoLokasyon.Id, aracLokasyon.Id, musteriLokasyon.Id);
    }

    // Tedarikten depoya dolu kabul + depodan araca tasima — aracta
    // satilabilir dolu bakiye kurar.
    private static async Task AracaDoluTasinAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur, int miktar)
    {
        await using var baglam = EnvanterBaglamiOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, miktar, "kabul-1");
        await yazici.YazAsync(
            fikstur.IsletmeId, fikstur.TupTuruId, HareketTuru.DepodanAraca,
            fikstur.DepoLokasyonId, StokDurumu.Dolu,
            fikstur.AracLokasyonId, StokDurumu.Dolu, miktar, "tasima-1");
    }

    private static async Task<int> BakiyeAsync(
        InventoryTenantVeritabaniBaglami baglam, Guid lokasyonId, Guid tupTuruId, StokDurumu durum) =>
        await baglam.StokBakiyeler
            .Where(b => b.LokasyonId == lokasyonId && b.TupTuruId == tupTuruId && b.StokDurumu == durum)
            .Select(b => (int?)b.Miktar)
            .SingleOrDefaultAsync() ?? 0;

    private sealed record Fikstur(
        Guid IsletmeId,
        Guid MusteriId,
        Guid TupTuruId,
        Guid DepoLokasyonId,
        Guid AracLokasyonId,
        Guid MusteriLokasyonId);

    private static SalesTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<SalesTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static InventoryTenantVeritabaniBaglami EnvanterBaglamiOlustur(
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
