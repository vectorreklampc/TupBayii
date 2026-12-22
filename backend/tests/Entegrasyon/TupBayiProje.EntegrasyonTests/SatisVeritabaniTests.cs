using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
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
        .. AccountingMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_SatisSemaSurumu_TablolariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, AccountingMigrationAdimlari.KasaOdemeTuruSurumu);

        Assert.True(await TabloVarMiAsync(dize, "satis"));
        Assert.True(await TabloVarMiAsync(dize, "satis_kalemi"));
        Assert.True(await TabloVarMiAsync(dize, "satis_odeme"));
        // TenantOps 8 + Customers 5 + Pricing 1 + Cylinders 4 +
        // Inventory 6 + Accounting 6 + Sales 5.
        Assert.Equal(36, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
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
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
                    Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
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
                "satis-tst-idem", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
                "satis-tst-idem", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
        // Replay ikinci cari etki uretmez — tek brut borc + tek tahsilat.
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync());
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
                "satis-tst-conf", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
                    "satis-tst-conf", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_IDEMPOTENCY_CONFLICT", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_AyniAnahtarFarkliKasaBaglami_KararliConflictVerir()
    {
        // Sozlesme §2.5 (TBP-146): kasaId/subeId istek ozeti kimliginin
        // parcasidir — ayni anahtar + ayni sepet fakat farkli kasa
        // baglamiyla retry, odemenin ilk kasaya kitaplandigini sessiz
        // replay ile gizleyemez; kararli conflict doner.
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
                "satis-tst-kasaconf", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-kasaconf", Simdi,
                    kasaId: Guid.NewGuid(), subeId: fikstur.SubeId));
            Assert.Contains("SATIS_IDEMPOTENCY_CONFLICT", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
        // Kasa etkisi ilk baglamda kaldi — tek kopru satiri, ikincisi yok.
        Assert.Equal(
            "1",
            await TekDegerSorAsync(
                dize,
                "SELECT count(*) FROM tup.kasa_hareket WHERE idempotency_key LIKE 'kasa-satis:%'"));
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
            fikstur.MusteriId, fikstur.TupTuruId, 2, 0, 500m, "Nakit", 1000m,
            kasaId: fikstur.KasaId, subeId: fikstur.SubeId);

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
                anahtar, Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
        decimal tutar,
        decimal depozito = 0m,
        Guid? iadeTupTuruId = null,
        decimal? listeFiyat = null,
        decimal indirim = 0m,
        string? gerekce = null,
        Guid? onay = null,
        Guid? kasaId = null,
        Guid? subeId = null)
    {
        var duz = new StringBuilder();
        duz.Append(musteriId?.ToString("D") ?? "-");
        duz.Append('|').Append(tupTuruId.ToString("D")).Append(':').Append(miktar)
            .Append(':').Append(bosIade)
            .Append(':').Append(fiyat.ToString(CultureInfo.InvariantCulture))
            .Append(':').Append(depozito.ToString(CultureInfo.InvariantCulture))
            .Append(':').Append(iadeTupTuruId?.ToString("D") ?? "-")
            .Append(':').Append(listeFiyat?.ToString(CultureInfo.InvariantCulture) ?? "-");
        duz.Append("||");
        duz.Append('|').Append(odemeTuru)
            .Append(':').Append(tutar.ToString(CultureInfo.InvariantCulture));
        duz.Append("||")
            .Append(indirim.ToString(CultureInfo.InvariantCulture))
            .Append(':').Append((gerekce ?? string.Empty).Trim())
            .Append(':').Append(onay?.ToString("D") ?? "-")
            .Append("||")
            .Append(kasaId?.ToString("D") ?? "-")
            .Append(':').Append(subeId?.ToString("D") ?? "-");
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
    public async Task TamamlaAsync_BosIadeliKalem_IadeHareketiVeBakiyeleriYazar()
    {
        // Sozlesme 2.3 adim 2: dolu teslim + bos iade ayni tx'te —
        // MusteridenBosAlim musteri Dolu'nu duser, araca Bos yazar;
        // parasal etki yok (genel toplam yalniz dolu satirlaridir).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 2, BirimFiyat: 500m, BosIadeMiktari: 1)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-iade1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
            Assert.Equal(1000m, satis.GenelToplam);
        }

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        var hareketler = await envanter.StokHareketler
            .Where(h => h.HareketTuru != HareketTuru.TedariktenDoluKabul.ToString() &&
                        h.HareketTuru != HareketTuru.DepodanAraca.ToString())
            .OrderBy(h => h.HareketTuru)
            .ToListAsync();

        var teslim = hareketler.Single(
            h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString());
        var iade = hareketler.Single(
            h => h.HareketTuru == HareketTuru.MusteridenBosAlim.ToString());

        Assert.Equal($"satis:{satisId}:1", teslim.HareketAnahtari);
        Assert.Equal($"satis:{satisId}:1:iade", iade.HareketAnahtari);
        Assert.Equal(1, iade.Miktar);
        Assert.Equal(fikstur.MusteriLokasyonId, iade.KaynakLokasyonId);
        Assert.Equal(fikstur.AracLokasyonId, iade.HedefLokasyonId);
        Assert.Equal(StokDurumu.Dolu, iade.KaynakDurumu);
        Assert.Equal(StokDurumu.Bos, iade.HedefDurumu);

        // Net bakiye: arac 5-2=3 dolu + 1 bos; musteri 2-1=1 dolu.
        Assert.Equal(3, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task TamamlaAsync_BosIadeSatisAdediniAsarsa_DomainReddeder()
    {
        // Iade, satis adedini asarsa net depozito iadesi dogar — defer
        // akisi olmadan domain fail-closed reddeder (ck_skalem_bos_sinir
        // DB savunmasi ayrica kanitlidir); orchestration'a hic girilmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m, BosIadeMiktari: 3)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-iade2", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString() ||
                                 h.HareketTuru == HareketTuru.MusteridenBosAlim.ToString()));
        Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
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
                satisId, fikstur.AracLokasyonId, fikstur.MusteriLokasyonId, Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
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
                satisId, fikstur.AracLokasyonId, fikstur.MusteriLokasyonId, Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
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
                "satis-tst-db", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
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

    [Fact]
    public async Task TamamlaAsync_MusteriliSatis_BrutBorcVeTahsilatSatirlariYazar()
    {
        // Sozlesme 2.4 brut ayrimi: genel toplam tek Borc, her
        // Nakit/Kart/Banka satiri ayri Alacak — net cari etki 0.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Satis satis;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 600m),
                 new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Kart, 400m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-cari1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        var hareketler = await cariDb.CariHareketler
            .Where(h => h.MusteriId == fikstur.MusteriId)
            .OrderBy(h => h.Turu).ThenBy(h => h.Tutar)
            .ToListAsync();

        Assert.Equal(3, hareketler.Count);
        var borc = hareketler.Single(h => h.Turu == CariHareketTuru.Borc);
        Assert.Equal(1000m, borc.Tutar);
        Assert.Equal("SAT-2026-000001", borc.BelgeNo);
        Assert.Equal($"satis-cari:{satis.Id}:borc", borc.IdempotencyAnahtari);

        var alacaklar = hareketler.Where(h => h.Turu == CariHareketTuru.Alacak).ToList();
        Assert.Equal([400m, 600m], alacaklar.Select(h => h.Tutar).ToList());
        Assert.All(alacaklar, h =>
            Assert.StartsWith($"satis-cari:{satis.Id}:tahsilat:", h.IdempotencyAnahtari));

        // Net cari etki tanim geregi genel_toplam - tahsilatlar = 0.
        var bakiye = hareketler.Sum(
            h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar);
        Assert.Equal(0m, bakiye);
    }

    [Fact]
    public async Task TamamlaAsync_CariSatirli_BakiyeNetCariKadarArtarVeVadeYazar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        await KrediSartiKurAsync(dize, tenantBaglami, fikstur, 10000m, vadeGunu: 30);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 600m),
                 new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Cari, 400m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-cari2", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        var hareketler = await cariDb.CariHareketler
            .Where(h => h.MusteriId == fikstur.MusteriId)
            .ToListAsync();

        // Borc=1000, Alacak=600; Cari satiri ayri kayit uretmez — net
        // bakiye etkisi tanim geregi cari satirinin tutaridir.
        Assert.Equal(2, hareketler.Count);
        var bakiye = hareketler.Sum(
            h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar);
        Assert.Equal(400m, bakiye);

        // Vade tarihi musteri kredi sartindan posting aninda hesaplanir.
        var borc = hareketler.Single(h => h.Turu == CariHareketTuru.Borc);
        Assert.Equal(
            DateOnly.FromDateTime(Simdi.UtcDateTime).AddDays(30), borc.VadeTarihi);
    }

    [Fact]
    public async Task TamamlaAsync_KrediLimitAsimi_PolitikaZorunluysaTamRollbackOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        await KrediSartiKurAsync(dize, tenantBaglami, fikstur, 100m, vadeGunu: null);
        // Varsayilan ayar: KrediLimitAsimiYoneticiOnayiZorunlu = true.

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Cari, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-kredi1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("KREDI_LIMIT_ASIMI", hata.Message);
        }

        // Tek-commit sinirinda: satis, kalem, odeme, stok hareketi,
        // cari kayit ve belge sayaci tamamen temiz.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
        Assert.Equal("0", await TekDegerSorAsync(
            dize,
            "SELECT coalesce(max(son_sira), 0) FROM tup.belge_numara_sayaci WHERE turu = 'SAT'"));
    }

    [Fact]
    public async Task TamamlaAsync_KrediLimitAsimi_PolitikaZorunsuzsa_CommitOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        await KrediSartiKurAsync(dize, tenantBaglami, fikstur, 100m, vadeGunu: null);
        await KomutCalistirAsync(
            dize,
            "UPDATE tup.isletme_operasyon_ayarlari " +
            "SET kredi_limit_asimi_yonetici_onayi_zorunlu = false " +
            $"WHERE isletme_id = '{fikstur.IsletmeId}'");

        Satis satis;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Cari, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kredi2", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await cariDb.CariHareketler
            .CountAsync(h => h.Turu == CariHareketTuru.Borc));
    }

    [Fact]
    public async Task TamamlaAsync_MusterisizSatis_CariPostingUretmez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Satis satis;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, null,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 980m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 980m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-cari3", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Null(satis.MusteriId);
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_DepozitoluSatis_EmanetVeDepozitoToplamiYazar()
    {
        // Sozlesme 2.3 adim 4 / SOT-CYL-003: depozito net adet uzerinden
        // genel toplama eklenir (2 dolu - 1 iade = 1 net); emanet kaydi
        // kalemin depozito snapshot'iyla ayni tx'te acilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Satis satis;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId,
                    Miktar: 2,
                    BirimFiyat: 500m,
                    BosIadeMiktari: 1,
                    DepozitoBirimTutari: 50m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1050m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-dep1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        Assert.Equal(1050m, satis.GenelToplam);
        var kalem = satis.Kalemler.Single();
        Assert.Equal(50m, kalem.DepozitoBirimTutari);
        Assert.Equal(50m, kalem.DepozitoTutari);

        // Emanet: tek Aktif kayit, satistaki depozito sartiyla.
        await using var cyl = CylindersBaglamiOlustur(dize, tenantBaglami);
        var emanet = await cyl.MusteriTupEmanetleri.SingleAsync();
        Assert.Equal(fikstur.MusteriId, emanet.MusteriId);
        Assert.Equal(fikstur.TupTuruId, emanet.TupTuruId);
        Assert.Equal(50m, emanet.DepozitoBirimTutari);
        Assert.Equal(EmanetDurumu.Aktif, emanet.Durum);

        // Brut borc depozito dahil genel toplami tasir.
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1050m, await cariDb.CariHareketler
            .Where(h => h.Turu == CariHareketTuru.Borc)
            .Select(h => h.Tutar)
            .SingleAsync());
    }

    [Fact]
    public async Task TamamlaAsync_MevcutEmanet_DepozitoSonAnlasmayaGuncellenir()
    {
        // Ikinci satis ayni (musteri, tup turu) icin yeni kayit acmaz —
        // Aktif donemin depozito sarti son anlasmaya guncellenir
        // (idempotent upsert; ux_emanet_aktif tek donemi zorlar).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 10);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, 2, 500m, DepozitoBirimTutari: 50m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1100m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-dep2a", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, 1, 500m, DepozitoBirimTutari: 75m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 575m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-dep2b", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using var cyl = CylindersBaglamiOlustur(dize, tenantBaglami);
        var emanetler = await cyl.MusteriTupEmanetleri.ToListAsync();
        var emanet = Assert.Single(emanetler);
        Assert.Equal(EmanetDurumu.Aktif, emanet.Durum);
        Assert.Equal(75m, emanet.DepozitoBirimTutari);
    }

    [Fact]
    public async Task TamamlaAsync_DepozitosuzMusteriliSatis_EmanetKaydiAcilir()
    {
        // Depozitosuz satirda bile musteri-tup iliskisi kaydedilir —
        // fiziksel adet ledger'dan turetilir (SOT-CYL-003 sinir kurali).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-dep3", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        }

        await using var cyl = CylindersBaglamiOlustur(dize, tenantBaglami);
        var emanet = await cyl.MusteriTupEmanetleri.SingleAsync();
        Assert.Equal(0m, emanet.DepozitoBirimTutari);
        Assert.Equal(EmanetDurumu.Aktif, emanet.Durum);
    }

    [Fact]
    public async Task TamamlaAsync_DepozitoMusterisiz_SatisDepozitoHatasiylaRollbackOlur()
    {
        // Depozito yukumlulugu emanet takibi gerektirir — musteri
        // baglantisi olmadan domain fail-closed reddeder, hicbir sahip
        // yazisi islenmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, null,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, 1, 500m, DepozitoBirimTutari: 50m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 550m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-dep4", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_DEPOZITO", hata.Message);
        }

        await using var cyl = CylindersBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cyl.MusteriTupEmanetleri.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        // Satis satiri da commit'lenmez — Taslak dahil hicbir iz kalmaz.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task Kisitlar_DepozitoVeBosSiniriniDbDerinligindeZorlar()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        var satisId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{satisId}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', 'Taslak', 0, " +
            "'k-dep', 'ozet', now())");

        // bos_iade > miktar depozito iadesi demektir — defer akisi
        // olmadan ck_skalem_bos_sinir reddeder (23514).
        await AssertSqlHatasiAsync(
            dize, "23514",
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar) VALUES (" +
            $"'{satisId}', 1, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 1, 2, 5, 5)");

        // depozito_tutari formulden sapamaz (23514).
        await AssertSqlHatasiAsync(
            dize, "23514",
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar, depozito_birim_tutari, depozito_tutari) VALUES (" +
            $"'{satisId}', 2, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 2, 0, 5, 10, 50, 999)");

        // Musterisiz satista depozitolu kalemle Tamamlandi gecisi
        // trigger tarafindan reddedilir.
        var depozitosuzId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{depozitosuzId}', '{fikstur.IsletmeId}', NULL, 'Taslak', 150, " +
            "'k-dep2', 'ozet', now()); " +
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar, depozito_birim_tutari, depozito_tutari) VALUES (" +
            $"'{depozitosuzId}', 1, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 1, 0, 100, 100, 50, 50); " +
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, tutar) " +
            $"VALUES ('{depozitosuzId}', 1, '{fikstur.IsletmeId}', 'Nakit', 150)");

        await AssertSqlHatasiAsync(
            dize, "P0001",
            $"UPDATE tup.satis SET durum = 'Tamamlandi', belge_no = 'SAT-2026-000009', " +
            $"tamamlanma_zamani = now() WHERE id = '{depozitosuzId}'");

        // Depozito dahil genel toplam kontrolu: kalem tutar+depozito
        // toplamina esit olmayan genel_toplam reddedilir.
        var toplamId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.satis (id, isletme_id, musteri_id, durum, genel_toplam, " +
            "idempotency_key, istek_ozeti, olusturma_zamani) VALUES (" +
            $"'{toplamId}', '{fikstur.IsletmeId}', '{fikstur.MusteriId}', 'Taslak', 100, " +
            "'k-dep3', 'ozet', now()); " +
            "INSERT INTO tup.satis_kalemi (satis_id, sira, isletme_id, tup_turu_id, miktar, " +
            "bos_iade_miktari, birim_fiyat, tutar, depozito_birim_tutari, depozito_tutari) VALUES (" +
            $"'{toplamId}', 1, '{fikstur.IsletmeId}', '{fikstur.TupTuruId}', 1, 0, 100, 100, 50, 50); " +
            "INSERT INTO tup.satis_odeme (satis_id, sira, isletme_id, odeme_turu, tutar) " +
            $"VALUES ('{toplamId}', 1, '{fikstur.IsletmeId}', 'Nakit', 100)");

        await AssertSqlHatasiAsync(
            dize, "P0001",
            $"UPDATE tup.satis SET durum = 'Tamamlandi', belge_no = 'SAT-2026-000010', " +
            $"tamamlanma_zamani = now() WHERE id = '{toplamId}'");
    }

    private static async Task KrediSartiKurAsync(
        string dize, DogrulanmisTenantBaglami tenantBaglami, Fikstur fikstur,
        decimal? limit, int? vadeGunu)
    {
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        cariDb.MusteriKrediSartlari.Add(
            MusteriKrediSarti.Olustur(
                fikstur.IsletmeId, fikstur.MusteriId, limit, vadeGunu, Simdi));
        await cariDb.SaveChangesAsync();
    }

    private static AccountingTenantVeritabaniBaglami CariBaglamiOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static SatisServisi ServisOlustur(
        SalesTenantVeritabaniBaglami baglam, DogrulanmisTenantBaglami tenantBaglami) =>
        new(baglam,
            new StokHareketSozlesmeUyarlayici(tenantBaglami),
            new BelgeNumaraSozlesmeUyarlayici(),
            new CariSatisPostingSozlesmeUyarlayici(tenantBaglami),
            new MusteriEmanetSozlesmeUyarlayici(tenantBaglami),
            new DegisimPolitikasiSozlesmeUyarlayici(tenantBaglami),
            new KasaHareketSozlesmeUyarlayici(tenantBaglami));

    private static CylindersTenantVeritabaniBaglami CylindersBaglamiOlustur(
        string baglantiDizesi, DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CylindersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, AccountingMigrationAdimlari.KasaOdemeTuruSurumu);
        return dize;
    }

    private static async Task<Fikstur> FiksturKurAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        bool farkliMarkaDegisimiIzinli = false,
        bool fiyatOnayiZorunlu = true)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        var kasa = Kasa.Olustur(isletme.Id, sube.Id, "POS Kasa", Simdi);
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
            var ayarlar = IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi);
            ayarlar.Guncelle(
                negatifStokIzinli: false,
                fiyatDegisikligiYoneticiOnayiZorunlu: fiyatOnayiZorunlu,
                krediLimitAsimiYoneticiOnayiZorunlu: true,
                sayimFarkiGerekceZorunlu: true,
                farkliMarkaDegisimiIzinli: farkliMarkaDegisimiIzinli,
                gunSonuFarkOnayiZorunlu: true,
                Simdi);
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.Depolar.Add(depo);
            baglam.IsletmeOperasyonAyarlari.Add(ayarlar);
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

        await using (var baglam = CariBaglamiOlustur(dize, tenantBaglami))
        {
            baglam.Kasalar.Add(kasa);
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
            depoLokasyon.Id, aracLokasyon.Id, musteriLokasyon.Id,
            sube.Id, kasa.Id);
    }

    [Fact]
    public async Task TamamlaAsync_AyniTurIade_ImplicitIzinSnapshotiYazilir()
    {
        // Sozlesme 2.5: ayni tup turu degisimi kabul listesine girmeden
        // implicit izinlidir; karar (marka + kapasite + sonuc) satira
        // snapshot yazilir — politika sonradan degisse belgelenir kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 2, BirimFiyat: 500m, BosIadeMiktari: 1)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-deg1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kalem = await oku.Satislar
            .SelectMany(satis => satis.Kalemler)
            .SingleAsync(kalem => kalem.SatisId == satisId);
        Assert.Equal(DegisimIzinSonucu.ImplicitIzin, kalem.DegisimSonucu);
        Assert.Equal("Aygaz", kalem.IadeMarka);
        Assert.Equal(12m, kalem.IadeKapasiteKg);
        Assert.Null(kalem.IadeTupTuruId);
    }

    [Fact]
    public async Task TamamlaAsync_CaprazTurKabuldeVeEsKapasite_IadeTuruHareketiyleTamamlanir()
    {
        // SOT-CYL-002 / sozlesme 2.5: iade markasi aktif kabul
        // listesinde (harf-duyarsiz) ve kapasiteler esitse capraz-tur
        // degisime izin verilir. MusteridenBosAlim hareketi iade edilen
        // tupun gercek turunde yazilir; karar KabulIzin olarak
        // snapshot'lanir. Kabul kaydi 'IPRAGAZ' olarak tutulur —
        // iade turunun markasi 'Ipragaz' ile eslesmelidir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, farkliMarkaDegisimiIzinli: true);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "6 kg Ipragaz Tupu", "Ipragaz", 12m,
            kabulMarkasi: "IPRAGAZ");
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                    BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-deg2", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var kalem = await oku.Satislar
            .SelectMany(satis => satis.Kalemler)
            .SingleAsync(kalem => kalem.SatisId == satisId);
        Assert.Equal(DegisimIzinSonucu.KabulIzin, kalem.DegisimSonucu);
        Assert.Equal("Ipragaz", kalem.IadeMarka);
        Assert.Equal(12m, kalem.IadeKapasiteKg);
        Assert.Equal(iadeTuruId, kalem.IadeTupTuruId);

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        var iade = await envanter.StokHareketler
            .SingleAsync(h => h.HareketTuru == HareketTuru.MusteridenBosAlim.ToString());
        Assert.Equal(iadeTuruId, iade.TupTuruId);
        Assert.Equal($"satis:{satisId}:1:iade", iade.HareketAnahtari);
        // Arac iade turunde 1 bos kazanir; musterinin iade-turu
        // dolu bakiyesi 0'a iner.
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.AracLokasyonId, iadeTuruId, StokDurumu.Bos));
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, iadeTuruId, StokDurumu.Dolu));
    }

    [Fact]
    public async Task TamamlaAsync_CaprazTurMarkaKabuldeDegil_SatisDegisimRollback()
    {
        // Kabul listesinde olmayan marka degisimi ret edilir —
        // SATIS_DEGISIM ile tam rollback; satis/hareket/cari izi yok.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, farkliMarkaDegisimiIzinli: true);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "12 kg Yabanci Tup", "Yabanci", 12m,
            kabulMarkasi: null);
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg3", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_DEGISIM", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.MusteridenBosAlim.ToString()));
        Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, iadeTuruId, StokDurumu.Dolu));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_CaprazTurKapasiteFarkli_SatisDegisimRollback()
    {
        // Marka kabulde olsa bile kapasiteler eslesmezse fiziksel
        // degisim yapilamaz — ret karari satisi tamamlanamaz yapar.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, farkliMarkaDegisimiIzinli: true);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "6 kg Ipragaz Tupu", "Ipragaz", 6m,
            kabulMarkasi: "Ipragaz");
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg4", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_DEGISIM", hata.Message);
            Assert.Contains("Kapasite", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_KabulPasif_SatisDegisimRollback()
    {
        // Pasiflestirilmis kabul satiri degerlendirmeye girmez —
        // ileriye donuk kural: karar ani sorgunun gordugu aktif liste.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, farkliMarkaDegisimiIzinli: true);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "12 kg Ipragaz Tupu", "Ipragaz", 12m,
            kabulMarkasi: "Ipragaz", kabulPasif: true);
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg5", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_DEGISIM", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_IadeTuruOzetAyrimi_AyniAnahtarFarkliIadeTuruConflictVerir()
    {
        // IadeTupTuruId istek ozetinin parcasidir — ayni anahtarla
        // yalniz iade turu farkli istek kararli conflict uretir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "12 kg Ipragaz Tupu", "Ipragaz", 12m,
            kabulMarkasi: "Ipragaz");
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var ilk = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m, BosIadeMiktari: 1)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-deg6", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            Assert.Equal(SatisDurumu.Tamamlandi, ilk.Durum);
        }

        // Her cagri kendi baglaminda yapilir — commit'lenen tx
        // referansi baglamda kalmaz.
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg6", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_IDEMPOTENCY_CONFLICT", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_IadeTuruBosIadeOlmadan_DomainReddeder()
    {
        // Iade tup turu ancak bos iade adedi olan kaleme verilir —
        // girdi tutarsizligi tx'e girilmeden reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await Assert.ThrowsAsync<ArgumentException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        IadeTupTuruId: fikstur.TupTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg7", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_MarkaIzniKapali_CaprazTurKabuldeOlsaRollback()
    {
        // SOT-CYL-002 ana anahtari (TBP-124): farkli_marka_degisimi_izinli
        // kapaliysa capraz degisim kabul listesinden bagimsiz reddedilir;
        // ayni-tur implicit izin bu kapidan etkilenmez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var iadeTuruId = await IadeTupTuruEkleAsync(
            dize, tenantBaglami, fikstur, "12 kg Ipragaz Tupu", "Ipragaz", 12m,
            kabulMarkasi: "Ipragaz");
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, iadeTuruId, 1);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m,
                        BosIadeMiktari: 1, IadeTupTuruId: iadeTuruId)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-deg8", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_DEGISIM", hata.Message);
            Assert.Contains("farkli marka", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_IndirimliOnayli_GenelToplamVeKayitYazilir()
    {
        // Sozlesme 4 / Figma 7:609: genel_toplam = ara toplam - indirim
        // + depozito; indirim gerekcesi ve onaylayan kullanici kimligi
        // satisa snapshot yazilir; cari brut borc indirimli toplamdir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var onaylayan = Guid.CreateVersion7();

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 2, BirimFiyat: 500m,
                    DepozitoBirimTutari: 50m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-fyt1", Simdi,
                indirimTutari: 100m, indirimGerekcesi: "Sadakat indirimi",
                fiyatOnayKullaniciId: onaylayan, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
            // 2x500 - 100 indirim + 2x50 depozito = 1000.
            Assert.Equal(1000m, satis.GenelToplam);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satis2 = await oku.Satislar.SingleAsync(satis => satis.Id == satisId);
        Assert.Equal(100m, satis2.IndirimTutari);
        Assert.Equal("Sadakat indirimi", satis2.IndirimGerekcesi);
        Assert.Equal(onaylayan, satis2.FiyatOnayKullaniciId);
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        var borc = await cariDb.CariHareketler
            .SingleAsync(h => h.Turu == CariHareketTuru.Borc);
        Assert.Equal(1000m, borc.Tutar);
    }

    [Fact]
    public async Task TamamlaAsync_IndirimOnaysizAyarAcik_SatisFiyatYetkiRollback()
    {
        // fiyat_degisikligi_yonetici_onayi_zorunlu acikken (varsayilan)
        // indirim > 0 onaysiz tamamlanamaz — SATIS_FIYAT_YETKI ile tam
        // rollback; satis/hareket/cari izi kalmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-fyt2", Simdi,
                    indirimTutari: 50m, indirimGerekcesi: "Kampanya", kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_FIYAT_YETKI", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(
            0,
            await envanter.StokHareketler
                .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_IndirimOnaysizAyarKapali_CommitOlur()
    {
        // Ayar kapaliysa onaysiz indirim serbest — yetki kurali
        // degerlendirme anindaki committed ayarla karar verir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami, fiyatOnayiZorunlu: false);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-fyt3", Simdi,
                indirimTutari: 50m, indirimGerekcesi: "Kampanya", kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
            Assert.Equal(450m, satis.GenelToplam);
        }
    }

    [Fact]
    public async Task TamamlaAsync_FiyatOverrideOnaysiz_SatisFiyatYetkiRollback()
    {
        // Liste fiyatindan sapmis kalem (birim <> liste) indirim
        // olmadan da yetki kapsamindadir — onaysiz tamamlanamaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 450m,
                        ListeBirimFiyati: 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-fyt4", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_FIYAT_YETKI", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task TamamlaAsync_FiyatOverrideOnayli_CommitVeSnapshotYazilir()
    {
        // Onayli override tamamlanir; liste ve uygulanan fiyat
        // snapshot'lari kaleme, onaylayan kimligi satisa yazilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var onaylayan = Guid.CreateVersion7();

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var satis = await servis.TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 1, BirimFiyat: 450m,
                    ListeBirimFiyati: 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-fyt5", Simdi,
                fiyatOnayKullaniciId: onaylayan, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satis2 = await oku.Satislar
            .Include(satis => satis.Kalemler)
            .SingleAsync(satis => satis.Id == satisId);
        var kalem = satis2.Kalemler.Single();
        Assert.Equal(500m, kalem.ListeBirimFiyati);
        Assert.Equal(450m, kalem.BirimFiyat);
        Assert.True(kalem.FiyatOverrideMi);
        Assert.Equal(onaylayan, satis2.FiyatOnayKullaniciId);
    }

    [Fact]
    public async Task TamamlaAsync_IndirimGerekcesizVeAraToplamAsimi_DomainReddeder()
    {
        // Pozitif indirim gerekce ister ve urun ara toplamini asamaz
        // (depozito indirilemez) — girdi hatalari tx'e girilmeden
        // reddedilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            await Assert.ThrowsAsync<ArgumentException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-fyt6", Simdi,
                    indirimTutari: 50m, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await servis.TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(
                        fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    "satis-tst-fyt7", Simdi,
                    indirimTutari: 600m, indirimGerekcesi: "Asiri", kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
            Assert.Contains("SATIS_INDIRIM", hata.Message);
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(0, await oku.Satislar.CountAsync());
    }

    [Fact]
    public async Task Sema_Trigger_IndirimOnaysizTamamlama_P0001()
    {
        // Yetki kurali servisten bagimsiz veri katmaninda da zorlanir:
        // ayar acikken indirim>0 tasiyan taslak onaysiz Tamamlandi'ye
        // cekilemez (P0001).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var taslak = await servis.TaslakOlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, Miktar: 1, BirimFiyat: 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 450m)],
                "satis-tst-fyt8", Simdi,
                indirimTutari: 50m, indirimGerekcesi: "Kampanya");
            satisId = taslak.Id;
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(async () =>
            await KomutCalistirAsync(
                dize,
                $"UPDATE tup.satis SET durum = 'Tamamlandi', " +
                $"belge_no = 'SAT-2026-000001', tamamlanma_zamani = now() " +
                $"WHERE id = '{satisId}'"));
        Assert.Equal("P0001", hata.SqlState);
        Assert.Contains("yonetici onayi", hata.MessageText);
    }

    // Ikinci bir tup turu + istege bagli degisim kabul kaydi ekler —
    // capraz-tur iade senaryolarinin fixtur kolu.
    [Fact]
    public async Task IptalEtAsync_TamamlandiSatis_TersEtkilerVeIptalDurumuYazar()
    {
        // Sozlesme 3: Tamamlandi -> Iptal tum etkileri tek tx'te geri
        // alir — ters stok hareketi (taraflar swap'li TersKayit) +
        // ters cari posting'ler; bakiyeler satis oncesine doner.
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
                "satis-iptal-1",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var iptal = await servis.IptalEtAsync(satisId, Simdi);
            Assert.Equal(SatisDurumu.Iptal, iptal.Durum);
            Assert.Equal(Simdi.UtcDateTime, iptal.IptalZamani?.UtcDateTime);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
            var orijinal = await envanter.StokHareketler
                .SingleAsync(h => h.HareketAnahtari == $"satis:{satisId}:1");
            var ters = await envanter.StokHareketler
                .SingleAsync(h => h.HareketAnahtari == $"satis-ters:{satisId}:1");
            Assert.Equal(HareketTuru.TersKayit.ToString(), ters.HareketTuru);
            Assert.Equal(orijinal.Id, ters.TersKayitId);
            Assert.Equal(orijinal.HedefLokasyonId, ters.KaynakLokasyonId);
            Assert.Equal(orijinal.HedefDurumu, ters.KaynakDurumu);
            Assert.Equal(orijinal.KaynakLokasyonId, ters.HedefLokasyonId);
            Assert.Equal(orijinal.Miktar, ters.Miktar);

            // Bakiyeler satis oncesine dondu: arac 5 dolu, musteri 0.
            Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
            Assert.Equal(0, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));

            // Cari: orijinal borc+tahsilat terslendi — net bakiye 0.
            await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
            var tersCari = await cariDb.CariHareketler
                .Where(h => h.TersKayitId != null)
                .ToListAsync();
            Assert.Equal(2, tersCari.Count);
            Assert.Contains(tersCari, h =>
                h.Turu == CariHareketTuru.Alacak && h.Tutar == 1000m &&
                h.IdempotencyAnahtari == $"satis-ters:{satisId}:borc");
            Assert.Contains(tersCari, h =>
                h.Turu == CariHareketTuru.Borc && h.Tutar == 600m &&
                h.IdempotencyAnahtari.StartsWith(
                    $"satis-ters:{satisId}:tahsilat:", StringComparison.Ordinal));
            var bakiye = await cariDb.CariHareketler
                .SumAsync(h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar);
            Assert.Equal(0m, bakiye);
        }
    }

    [Fact]
    public async Task IptalEtAsync_TekrarCagri_IdempotentReplayIkinciEtkiUretmez()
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
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-iptal-2",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var ilk = await servis.IptalEtAsync(satisId, Simdi);
            var ikinci = await servis.IptalEtAsync(satisId, Simdi);
            Assert.Equal(ilk.Id, ikinci.Id);
            Assert.Equal(SatisDurumu.Iptal, ikinci.Durum);
        }

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.TersKayit.ToString()));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync(h => h.TersKayitId != null));
    }

    [Fact]
    public async Task IptalEtAsync_TaslakSatis_SadeceDurumDegisir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satisId = (await servis.TaslakOlusturAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                "satis-iptal-3",
                Simdi)).Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var iptal = await servis.IptalEtAsync(satisId, Simdi);
            Assert.Equal(SatisDurumu.Iptal, iptal.Durum);
        }

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await envanter.StokHareketler.CountAsync());
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(0, await cariDb.CariHareketler.CountAsync());
    }

    [Fact]
    public async Task TersSatisOlusturAsync_TamAkis_ReversalBelgeVeTersEtkilerYazar()
    {
        // Sozlesme 3: reversal satis kendi SAT belge nosuyla Tamamlandi
        // dogar, orijinalini isaretler; orijinal Ters'e gecer ve
        // reversal'a isaret eder — cift yonlu bag.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        await MusteriyeDoluVerAsync(dize, tenantBaglami, fikstur, fikstur.TupTuruId, 1);

        Guid orijinalId, tersId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            orijinalId = (await servis.TamamlaAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(
                    fikstur.TupTuruId, 2, 500m, BosIadeMiktari: 1, DepozitoBirimTutari: 100m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1100m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-ters-1",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var ters = await servis.TersSatisOlusturAsync(
                fikstur.IsletmeId, orijinalId, Simdi);
            tersId = ters.Id;

            Assert.Equal(SatisDurumu.Tamamlandi, ters.Durum);
            Assert.Equal("SAT-2026-000002", ters.BelgeNo);
            Assert.Equal(orijinalId, ters.TersSatisId);
            Assert.Equal($"satis-ters:{orijinalId}", ters.IdempotencyAnahtari);
            Assert.Equal(1100m, ters.GenelToplam);
            Assert.Single(ters.Kalemler);
            Assert.Single(ters.Odemeler);
            var tersKalem = ters.Kalemler.Single();
            Assert.Equal(1, tersKalem.BosIadeMiktari);
            Assert.Equal(DegisimIzinSonucu.ImplicitIzin, tersKalem.DegisimSonucu);
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var orijinal = await baglam.Satislar.SingleAsync(s => s.Id == orijinalId);
            Assert.Equal(SatisDurumu.Ters, orijinal.Durum);
            Assert.Equal(tersId, orijinal.TersSatisId);
            Assert.NotNull(orijinal.TersZamani);

            await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
            var tersAnahtarlar = await envanter.StokHareketler
                .Where(h => h.HareketTuru == HareketTuru.TersKayit.ToString())
                .Select(h => h.HareketAnahtari)
                .ToListAsync();
            Assert.Equal(2, tersAnahtarlar.Count);
            Assert.Contains($"satis-ters:{orijinalId}:1", tersAnahtarlar);
            Assert.Contains($"satis-ters:{orijinalId}:1:iade", tersAnahtarlar);

            // Bakiyeler satis oncesine dondu: arac 4 dolu (5-2+iade 1
            // zaten satis akisinda bos idi) — hesap: satis oncesi arac
            // 5 dolu / musteri 1 dolu / 0 bos; reversal sonrasi ayni.
            Assert.Equal(5, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
            Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));
            Assert.Equal(1, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
            Assert.Equal(0, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Bos));

            await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
            Assert.Equal(2, await cariDb.CariHareketler.CountAsync(h => h.TersKayitId != null));
            var bakiye = await cariDb.CariHareketler
                .SumAsync(h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar);
            Assert.Equal(0m, bakiye);
        }
    }

    [Fact]
    public async Task TersSatisOlusturAsync_TekrarCagri_AyniReversaliReplayEder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid orijinalId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            orijinalId = (await servis.TamamlaAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-ters-2",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var ilk = await servis.TersSatisOlusturAsync(fikstur.IsletmeId, orijinalId, Simdi);
            var ikinci = await servis.TersSatisOlusturAsync(fikstur.IsletmeId, orijinalId, Simdi);
            Assert.Equal(ilk.Id, ikinci.Id);

            // Orijinalin tek reversal'i var — satis tablosunda 2 satir.
            Assert.Equal(2, await baglam.Satislar.CountAsync());
        }

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.TersKayit.ToString()));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        // Brut borc + nakit tahsilati — ikisinin de tersi yazildi,
        // ikinci cagri tekrar uretmedi.
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync(h => h.TersKayitId != null));
    }

    [Fact]
    public async Task TersSatisOlusturAsync_TaslakVeyaIptalOrijinal_Reddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        Guid taslakId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            taslakId = (await servis.TaslakOlusturAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                "satis-ters-3",
                Simdi)).Id;
        }

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            var hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => servis.TersSatisOlusturAsync(fikstur.IsletmeId, taslakId, Simdi));
            Assert.Contains("SATIS_DURUM", hata.Message);

            // Iptal edilmis satis da terslenemez.
            await servis.IptalEtAsync(taslakId, Simdi);
            hata = await Assert.ThrowsAsync<InvalidOperationException>(
                () => servis.TersSatisOlusturAsync(fikstur.IsletmeId, taslakId, Simdi));
            Assert.Contains("SATIS_DURUM", hata.Message);
        }
    }

    [Fact]
    public async Task TersSatisOlusturAsync_EszamanliIkiCagri_TekReversalUretir()
    {
        // FOR UPDATE orijinali serilestirir: kazanan reversal'i yazar,
        // kaybeden kilidin ardindan durum=Ters gorur ve bagli reversal'i
        // replay eder — tek reversal belgesi, tek ters-etki seti.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid orijinalId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            orijinalId = (await servis.TamamlaAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-ters-yaris",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
        }

        // Her cagri kendi baglaminda — EF context'i tx'e bagli oldugundan
        // eszamanli cagrilar baglam paylasamaz.
        var birinci = Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await ServisOlustur(baglam, tenantBaglami)
                .TersSatisOlusturAsync(fikstur.IsletmeId, orijinalId, Simdi);
        });
        var ikinci = Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await ServisOlustur(baglam, tenantBaglami)
                .TersSatisOlusturAsync(fikstur.IsletmeId, orijinalId, Simdi);
        });
        var sonuclar = await Task.WhenAll(birinci, ikinci);

        Assert.Equal(sonuclar[0].Id, sonuclar[1].Id);
        Assert.Equal(SatisDurumu.Tamamlandi, sonuclar[0].Durum);

        await using var baglam2 = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(2, await baglam2.Satislar.CountAsync());
        var orijinal = await baglam2.Satislar.SingleAsync(s => s.Id == orijinalId);
        Assert.Equal(SatisDurumu.Ters, orijinal.Durum);
        Assert.Equal(sonuclar[0].Id, orijinal.TersSatisId);

        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.TersKayit.ToString()));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync(h => h.TersKayitId != null));
    }

    [Fact]
    public async Task IptalVeTers_Eszamanli_TekKazananTekTersEtkiUretir()
    {
        // Iptal ve reversal ayni orijinal satis satirini FOR UPDATE
        // kilitler — yalniz biri commit'ler; kaybeden terminal durum
        // kapisinda SATIS_DURUM alir. Ters etki tek set yazilir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid orijinalId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            orijinalId = (await servis.TamamlaAsync(
                fikstur.IsletmeId,
                fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId,
                fikstur.MusteriLokasyonId,
                "satis-iptal-ters-yaris",
                Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
        }

        static async Task<object> GuvenliCalistirAsync(Func<Task<Satis>> cagri)
        {
            try
            {
                return await cagri();
            }
            catch (InvalidOperationException hata)
            {
                return hata;
            }
        }

        var iptalGorevi = Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await GuvenliCalistirAsync(
                () => ServisOlustur(baglam, tenantBaglami)
                    .IptalEtAsync(orijinalId, Simdi));
        });
        var tersGorevi = Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await GuvenliCalistirAsync(
                () => ServisOlustur(baglam, tenantBaglami)
                    .TersSatisOlusturAsync(fikstur.IsletmeId, orijinalId, Simdi));
        });
        var sonuclar = await Task.WhenAll(iptalGorevi, tersGorevi);

        var basarili = sonuclar.OfType<Satis>().ToList();
        var reddedilen = sonuclar.OfType<InvalidOperationException>().ToList();
        Assert.Single(basarili);
        Assert.Single(reddedilen);
        Assert.Contains("SATIS_DURUM", reddedilen[0].Message);

        await using var baglam2 = BaglamOlustur(dize, tenantBaglami);
        var orijinal = await baglam2.Satislar.SingleAsync(s => s.Id == orijinalId);
        Assert.Contains(orijinal.Durum, new[] { SatisDurumu.Iptal, SatisDurumu.Ters });
        // Ters kazandiysa reversal belgesi de tablodadir.
        Assert.Equal(
            orijinal.Durum == SatisDurumu.Ters ? 2 : 1,
            await baglam2.Satislar.CountAsync());

        // Hangi akis kazanirsa kazansin ters etki tek set: 1 stok
        // TersKayit + borc/tahsilat tersleri (2 cari satir).
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.TersKayit.ToString()));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync(h => h.TersKayitId != null));
    }

    [Fact]
    public async Task TamamlaAsync_FarkliAnahtarSonStokYarisi_TekKazanan()
    {
        // GS-TBP-127-04a: iki farkli idempotency anahtari ayni stok
        // bakiye satirini yarisir — bakiye decrement atomik/kilitli
        // oldugundan tam olarak biri commit'ler; kaybeden ck_bakiye_miktar
        // (23514, negatif bakiye) ile rollback olur. Sessiz
        // last-write-wins veya cift stok dusumu gozlenemez.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 1);

        // Gercek yarisi garantile: arac bakiye satirini dis bir tx'de
        // FOR UPDATE tutup iki cagriyi da kilit bekleyicisi yap,
        // sonra kilidi birak — ikisi ayni satir uzerinde serilesir.
        await using var kilitBaglantisi = new NpgsqlConnection(dize);
        await kilitBaglantisi.OpenAsync();
        await using var kilitIslemi = await kilitBaglantisi.BeginTransactionAsync();
        await using (var komut = new NpgsqlCommand(
            "SELECT miktar FROM tup.stok_bakiye WHERE isletme_id = " +
            $"'{fikstur.IsletmeId}' AND lokasyon_id = '{fikstur.AracLokasyonId}' " +
            $"AND tup_turu_id = '{fikstur.TupTuruId}' AND stok_durumu = 'Dolu' " +
            "FOR UPDATE",
            kilitBaglantisi, kilitIslemi))
        {
            await komut.ExecuteNonQueryAsync();
        }

        static async Task<object> GuvenliCalistirAsync(Func<Task<Satis>> cagri)
        {
            try
            {
                return await cagri();
            }
            catch (Exception hata)
            {
                return hata;
            }
        }

        Task<object> Cagri(string anahtar) => Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await GuvenliCalistirAsync(
                () => ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
                    fikstur.IsletmeId, fikstur.MusteriId,
                    [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                    [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                    fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                    anahtar, Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
        });

        var gorevA = Cagri("satis-yaris-a");
        var gorevB = Cagri("satis-yaris-b");
        // En az bir yarismaci kilit bekleyicisi olmadan yarisi
        // baslatma — aksi halde sirali yurutme yaris kaniti sayilmaz.
        await KilitBekleyicisiGorAsync(dize);
        await kilitIslemi.CommitAsync();
        var sonuclar = await Task.WhenAll(gorevA, gorevB);

        var basarili = sonuclar.OfType<Satis>().ToList();
        var hatali = sonuclar.OfType<Exception>().ToList();
        Assert.Single(basarili);
        Assert.Single(hatali);
        Assert.Equal(SatisDurumu.Tamamlandi, basarili[0].Durum);
        Assert.Equal("SAT-2026-000001", basarili[0].BelgeNo);
        // Kaybeden beklenen ret nedeni: ck_bakiye_miktar (23514) —
        // yetersiz stok yoluyla ayni kararli hata ailesi (EF sararsa
        // DbUpdateException icinde PostgresException gelir).
        var pg = hatali[0] as PostgresException
            ?? hatali[0].InnerException as PostgresException;
        Assert.NotNull(pg);
        Assert.Equal("23514", pg.SqlState);

        // Final state exact: tek satis, tek teslim hareketi, arac 1 -> 0,
        // musteri 0 -> 1; belge sayaci tek artti.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        Assert.Equal(1, await oku.Satislar.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        Assert.Equal(0, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(1, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal("1", await TekDegerSorAsync(
            dize,
            "SELECT son_sira FROM tup.belge_numara_sayaci WHERE turu = 'SAT'"));
    }

    [Fact]
    public async Task TaslagiTamamlaAsync_EszamanliIkiCagri_TekTamamlanma()
    {
        // GS-TBP-127-04b: ayni taslak iki eszamanli tamamlama cagrisi
        // alir — satis satiri FOR UPDATE serilestirir; kaybeden durum
        // kapisinda SATIS_DURUM ile reddedilir, stok/cari etkisi tek kalir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var servis = ServisOlustur(baglam, tenantBaglami);
            satisId = (await servis.TaslakOlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 1000m)],
                "satis-taslak-yaris", Simdi)).Id;
        }

        // Iki cagriyi da satis satirinin FOR UPDATE'inde beklet, sonra
        // kilidi birak — gercek eszamanli yaris.
        await using var kilitBaglantisi = new NpgsqlConnection(dize);
        await kilitBaglantisi.OpenAsync();
        await using var kilitIslemi = await kilitBaglantisi.BeginTransactionAsync();
        await using (var komut = new NpgsqlCommand(
            $"SELECT id FROM tup.satis WHERE id = '{satisId}' FOR UPDATE",
            kilitBaglantisi, kilitIslemi))
        {
            await komut.ExecuteNonQueryAsync();
        }

        static async Task<object> GuvenliCalistirAsync(Func<Task<Satis>> cagri)
        {
            try
            {
                return await cagri();
            }
            catch (InvalidOperationException hata)
            {
                return hata;
            }
        }

        Task<object> Cagri() => Task.Run(async () =>
        {
            await using var baglam = BaglamOlustur(dize, tenantBaglami);
            return await GuvenliCalistirAsync(
                () => ServisOlustur(baglam, tenantBaglami).TaslagiTamamlaAsync(
                    satisId, fikstur.AracLokasyonId, fikstur.MusteriLokasyonId, Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId));
        });

        var gorevA = Cagri();
        var gorevB = Cagri();
        await KilitBekleyicisiGorAsync(dize);
        await kilitIslemi.CommitAsync();
        var sonuclar = await Task.WhenAll(gorevA, gorevB);

        var basarili = sonuclar.OfType<Satis>().ToList();
        var reddedilen = sonuclar.OfType<InvalidOperationException>().ToList();
        Assert.Single(basarili);
        Assert.Single(reddedilen);
        Assert.Contains("SATIS_DURUM", reddedilen[0].Message);
        Assert.Equal(SatisDurumu.Tamamlandi, basarili[0].Durum);
        Assert.Equal("SAT-2026-000001", basarili[0].BelgeNo);

        // Final state exact: tek satis Tamamlandi, kalem/odeme tek
        // set, tek teslim hareketi, bakiye 5 -> 3 / 0 -> 2, cari 2
        // satir, sayac 1.
        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var satis = await oku.Satislar.SingleAsync();
        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal(1, await oku.SatisKalemleri.CountAsync());
        Assert.Equal(1, await oku.SatisOdemeleri.CountAsync());
        await using var envanter = EnvanterBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(1, await envanter.StokHareketler
            .CountAsync(h => h.HareketTuru == HareketTuru.AractanMusteriyeTeslim.ToString()));
        Assert.Equal(3, await BakiyeAsync(envanter, fikstur.AracLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        Assert.Equal(2, await BakiyeAsync(envanter, fikstur.MusteriLokasyonId, fikstur.TupTuruId, StokDurumu.Dolu));
        await using var cariDb = CariBaglamiOlustur(dize, tenantBaglami);
        Assert.Equal(2, await cariDb.CariHareketler.CountAsync());
        Assert.Equal("1", await TekDegerSorAsync(
            dize,
            "SELECT son_sira FROM tup.belge_numara_sayaci WHERE turu = 'SAT'"));
    }

    private static async Task<Guid> IadeTupTuruEkleAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        string ad,
        string marka,
        decimal kapasiteKg,
        string? kabulMarkasi,
        bool kabulPasif = false)
    {
        var tupTuru = TupTuru.Olustur(fikstur.IsletmeId, ad, marka, kapasiteKg, Simdi);
        await using var baglam = CylindersBaglamiOlustur(dize, tenantBaglami);
        baglam.TupTurleri.Add(tupTuru);
        if (kabulMarkasi is not null)
        {
            var kabul = TupDegisimKabul.Olustur(fikstur.IsletmeId, kabulMarkasi, Simdi);
            if (kabulPasif)
            {
                kabul.Pasiflestir(Simdi.AddDays(1));
            }

            baglam.TupDegisimKabulleri.Add(kabul);
        }

        await baglam.SaveChangesAsync();
        return tupTuru.Id;
    }

    // Musterinin elinde iade edecegi dolu tupu kurar — tedarik ->
    // depo -> arac -> musteri teslim zinciri (verilen turde).
    private static async Task MusteriyeDoluVerAsync(
        string dize,
        DogrulanmisTenantBaglami tenantBaglami,
        Fikstur fikstur,
        Guid tupTuruId,
        int miktar)
    {
        await using var baglam = EnvanterBaglamiOlustur(dize, tenantBaglami);
        var yazici = new StokHareketYazici(baglam);
        await yazici.YazAsync(
            fikstur.IsletmeId, tupTuruId, HareketTuru.TedariktenDoluKabul,
            null, null, fikstur.DepoLokasyonId, StokDurumu.Dolu, miktar,
            $"kabul-iade-{tupTuruId}");
        await yazici.YazAsync(
            fikstur.IsletmeId, tupTuruId, HareketTuru.DepodanAraca,
            fikstur.DepoLokasyonId, StokDurumu.Dolu,
            fikstur.AracLokasyonId, StokDurumu.Dolu, miktar,
            $"tasima-iade-{tupTuruId}");
        await yazici.YazAsync(
            fikstur.IsletmeId, tupTuruId, HareketTuru.AractanMusteriyeTeslim,
            fikstur.AracLokasyonId, StokDurumu.Dolu,
            fikstur.MusteriLokasyonId, StokDurumu.Dolu, miktar,
            $"teslim-iade-{tupTuruId}");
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

    [Fact]
    public async Task TamamlaAsync_KasaKoprusu_SatisTahsilatSatirlariVardiyasizYazilir()
    {
        // Sozlesme §2.5 (TBP-146): Cari disindaki her odeme satiri
        // 'kasa-satis:{satisId}:{sira}' anahtarli SatisTahsilat kopru
        // satiri olarak ayni commit'te yazilir; odeme_turu
        // satis_odeme turunden kopyalanir. Acik vardiya yoksa
        // vardiya_id null kalir — satis bloklanmaz.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var satis = await ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 2, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 600m),
                 new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Kart, 400m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kasa1", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using var oku = CariBaglamiOlustur(dize, tenantBaglami);
        var satirlar = await oku.KasaHareketler.AsNoTracking()
            .Where(h => h.KasaId == fikstur.KasaId)
            .OrderBy(h => h.IdempotencyAnahtari)
            .ToListAsync();
        Assert.Equal(2, satirlar.Count);
        Assert.All(satirlar, h =>
        {
            Assert.Equal(KasaHareketTuru.SatisTahsilat, h.Turu);
            Assert.Equal(KasaHareketYonu.Giris, h.Yon);
            Assert.Null(h.VardiyaId);
            Assert.Equal("SAT-2026-000001", h.BelgeNo);
        });
        Assert.Equal("Nakit", satirlar[0].OdemeTuru);
        Assert.Equal(600m, satirlar[0].Tutar);
        Assert.Equal($"kasa-satis:{satisId}:1", satirlar[0].IdempotencyAnahtari);
        Assert.Equal("Kart", satirlar[1].OdemeTuru);
        Assert.Equal(400m, satirlar[1].Tutar);
        Assert.Equal($"kasa-satis:{satisId}:2", satirlar[1].IdempotencyAnahtari);
    }

    [Fact]
    public async Task TamamlaAsync_AcikVardiya_KasaSatirlariVardiyaIleYazilir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);
        var vardiya = await new KasaServisi(CariBaglamiOlustur(dize, tenantBaglami))
            .KasaAcisAsync(fikstur.IsletmeId, fikstur.KasaId, 100m, Guid.CreateVersion7(), "acis-1", Simdi);

        Guid satisId;
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var satis = await ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kasa2", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
            satisId = satis.Id;
        }

        await using var oku = CariBaglamiOlustur(dize, tenantBaglami);
        var satir = await oku.KasaHareketler.AsNoTracking()
            .SingleAsync(h => h.IdempotencyAnahtari == $"kasa-satis:{satisId}:1");
        Assert.Equal(vardiya.Id, satir.VardiyaId);
    }

    [Fact]
    public async Task TamamlaAsync_KasaContextYok_SatisKasaRetVeTekIzBirakmaz()
    {
        // Tahsilat iceren satista kasa context'i zorunludur — ret satis
        // satiri dahil hicbir iz birakmaz (tek tx rollback).
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kasa3", Simdi));
        Assert.Contains("SATIS_KASA", hata.Message);
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.satis"));
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task TamamlaAsync_PasifKasa_VeyaYanlisSube_KasaUygunsu()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kasa4", Simdi,
                kasaId: fikstur.KasaId, subeId: Guid.CreateVersion7()));
        Assert.Contains("KASA_UYGUNSUZ", hata.Message);
    }

    [Fact]
    public async Task TamamlaAsync_CariOdeme_KasaContextGerekmez()
    {
        // Tamamen Cari satis kasa satiri uretmez — kasaId opsiyoneldir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var satis = await ServisOlustur(baglam, tenantBaglami).TamamlaAsync(
            fikstur.IsletmeId, fikstur.MusteriId,
            [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
            [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Cari, 500m)],
            fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
            "satis-tst-kasa5", Simdi);
        Assert.Equal(SatisDurumu.Tamamlandi, satis.Durum);
        Assert.Equal(0, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task TamamlaAsync_Replay_KasaKopruSatirlariIkinciEtkiUretmez()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);
        await AracaDoluTasinAsync(dize, tenantBaglami, fikstur, 5);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = ServisOlustur(baglam, tenantBaglami);
        var birinci = await servis.TamamlaAsync(
            fikstur.IsletmeId, fikstur.MusteriId,
            [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
            [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
            fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
            "satis-tst-kasa6", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);
        var ikinci = await servis.TamamlaAsync(
            fikstur.IsletmeId, fikstur.MusteriId,
            [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
            [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
            fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
            "satis-tst-kasa6", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId);

        Assert.Equal(birinci.Id, ikinci.Id);
        Assert.Equal(1, await KayitSayisiAsync(dize, "tup.kasa_hareket"));
    }

    [Fact]
    public async Task IptalEtAsync_KasaKopruSatirlari_TerslenirVeBeklenenSifirlanir()
    {
        // Satis iptali kopru satirlarini ayni tx'te tersler — beklenen
        // kasa ozeti net sifira doner (kasa acilis devri sifir).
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
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                fikstur.AracLokasyonId, fikstur.MusteriLokasyonId,
                "satis-tst-kasa7", Simdi, kasaId: fikstur.KasaId, subeId: fikstur.SubeId)).Id;
            await servis.IptalEtAsync(satisId, Simdi);
        }

        await using var oku = CariBaglamiOlustur(dize, tenantBaglami);
        var satirlar = await oku.KasaHareketler.AsNoTracking()
            .OrderBy(h => h.KayitZamani).ToListAsync();
        Assert.Equal(2, satirlar.Count);
        Assert.Equal(KasaHareketTuru.TersKayit, satirlar[1].Turu);
        Assert.Equal(satirlar[0].Id, satirlar[1].TersKayitId);
        Assert.Equal("Nakit", satirlar[1].OdemeTuru);

        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        var ozet = await new GunSonuSozlesmeUyarlayici().BeklenenKasaAsync(
            baglanti, null, fikstur.IsletmeId, fikstur.KasaId,
            KasaHareket.IsGunuTuret(Simdi));
        Assert.Equal(0m, ozet.BeklenenNakit);
    }

    [Fact]
    public async Task TaslakOlusturAsync_RezerveTersPrefixliAnahtar_KararliHataIleReddedilir()
    {
        // TBP-181: client anahtari 'satis-ters:' prefix'ini tasiyamaz —
        // rapor_satis_gun brut filtresi ('satis-ters:%') spooflanip
        // tamamlanan satisin rapordan dusmesi engellenir.
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var fikstur = await FiksturKurAsync(dize, tenantBaglami);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var servis = ServisOlustur(baglam, tenantBaglami);
        var hata = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await servis.TaslakOlusturAsync(
                fikstur.IsletmeId, fikstur.MusteriId,
                [new SatisServisi.SatisKalemiGirdisi(fikstur.TupTuruId, 1, 500m)],
                [new SatisServisi.SatisOdemeGirdisi(OdemeTuru.Nakit, 500m)],
                $"satis-ters:{Guid.NewGuid()}", Simdi));
        Assert.StartsWith("SATIS_ANAHTAR_REZERVE", hata.Message);
    }

    private sealed record Fikstur(
        Guid IsletmeId,
        Guid MusteriId,
        Guid TupTuruId,
        Guid DepoLokasyonId,
        Guid AracLokasyonId,
        Guid MusteriLokasyonId,
        Guid SubeId,
        Guid KasaId);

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
