using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Fleet.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Orders.Domain;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// TBP-132 / SOT-ORD-002 + sozlesme 2.2/4: dispatch kuyrugu ve atama.
// GorevOlustur: siparis Olusturuldu'dayken Bekliyor gorevi acar —
// gorev:{siparisId} dogal anahtarinin replay'i aktif gorevi dondurur
// (yeni key uretilmez).
// GorevAta tek-tx atomic claim: gorev satiri FOR UPDATE kilitlenir,
// gerekli kapasite siparis kalemleri x tup_turu uzerinden hesaplanir,
// Fleet uygunluk sonucu ayni tx icinde alinir, arac stok lokasyonu
// snapshot'lanir, gorev Atandi + siparis Atandi ayni commit'te yazilir.
// Yarismada unique ihlalleri (ux_gorev_kurye_aktif / ux_gorev_arac_aktif)
// ve kaybeden atama durumu kararli ATAMA_CAKISMA'ya cevrilir.
// TBP-133 / sozlesme 2.5: GorevYukle tek-tx orchestration — gorev
// Atandi'da kalir, teslimat Planlandi->Yuklendi (ITeslimatSozlesmesi),
// her kalem icin depo->arac hareketi (IStokHareketSozlesmesi,
// 'yukle:{teslimatId}:{sira}'); teslimat zaten Yuklendi ise replay
// no-op. GorevBosalt fiziksel arac->depo transferi yazar; gorev/
// teslimat kapanisi uretmez (iade kapanis TBP-138).
// TBP-135 / sozlesme 2.4: GorevTeslimEt tek-tx tamamlama —
// gorev/siparis FOR UPDATE dogrulanir (gorev Atandi, siparis Yolda),
// her kalem icin arac->musteri + musteri->arac bos hareketleri
// ('teslim:{teslimatId}:{sira}' / 'teslim-bos:{...}:{sira}'), emanet
// sarti kalemden yazilir, teslimat+deneme TeslimEdildi + kanit
// (alinan bos + not), siparis TeslimEdildi + gorev Tamamlandi ayni
// commit'te kapanir. Herhangi bir adim duserse tum tx rollback —
// kismi teslimat/stok/emanet kalmaz. Gorev Tamamlandi ise replay
// no-op; hareket anahtarlari deterministik oldugundan ikinci yazim
// zaten veri katmaninda reddedilir.
public sealed class DispatchServisi(
    OrdersTenantVeritabaniBaglami baglam,
    IAracUygunlukSozlesmesi aracUygunluk,
    IStokHareketSozlesmesi stokHareket,
    ITeslimatSozlesmesi teslimat,
    IMusteriEmanetSozlesmesi emanet,
    ITeslimatTahsilatSozlesmesi teslimatTahsilat,
    IStokSayimSozlesmesi iadeSayim)
{
    // Teslim kalemi girdisi: siparis kalem sirasi, musteriden alinan
    // bos adet (0..kalem miktari — beklenen EMPTY kalem miktarina
    // esittir) ve depozito birim tutari snapshot'i (satis ile ayni
    // kural: son anlasilan sart emanet kaydina islenir; 0 =
    // depozitosuz). Her siparis kalemi icin tam bir kayit zorunlu.
    // NOT: TeslimEt sozlesme 2.4 geregince tam-adet semantigi tasir —
    // teslim edilen dolu adedi kalem miktaridir; kismi teslim kapali
    // durum kumesinde tanimli degildir (eksik teslim senaryosu
    // Basarisiz + iade akisidir). Kalem-basi teslim adedi alani
    // sozlesme degisikligi gerektirir.
    public sealed record TeslimKalemiGirdisi(
        int KalemSira, int AlinanBos, decimal DepozitoBirimTutari);

    // Bosaltma kalemi: hangi tup turunden hangi durumda kac adet depoya
    // donecek. Durum gerekir — arac hem dolu hem bos tasiyabilir.
    public sealed record BosaltmaKalemiGirdisi(Guid TupTuruId, bool DoluMu, int Miktar);

    // Iade sayimi kalemi: tur donusunde sayilan fiziksel miktar —
    // depoya donen adet ayni zamanda araçta sayilan adettir (arac
    // lokasyonundaki sistem bakiyesiyle fark reconciliation
    // tutanagina yazilir).
    public sealed record IadeKalemiGirdisi(Guid TupTuruId, bool DoluMu, int SayilanMiktar);

    public async Task<TeslimatGorevi> GorevOlusturAsync(
        Guid isletmeId,
        Guid siparisId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var mevcut = await AktifGorevGetirAsync(isletmeId, siparisId, iptal);
        if (mevcut is not null)
        {
            return mevcut;
        }

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Siparisi FOR UPDATE kilitle — uygunluk okumasi ile gorev
            // insert'i ayni tx'te; aradaki eszamanli durum degisimi
            // gorev acmayi engelleyemez.
            string? kilitDurum = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum FROM tup.siparis " +
                "WHERE isletme_id = @i AND id = @s FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@s", siparisId);
                kilitDurum = (string?)await kilitKomut.ExecuteScalarAsync(iptal);
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: aktif siparis bulunamadi ({siparisId}).");
            }

            // Yeniden-dispatch (TBP-137): onceki gorev iptal edilmisse
            // siparis Atandi'da kalir — o durumda da gorev acilabilir.
            if (kilitDurum != SiparisDurumu.Olusturuldu.ToString() &&
                kilitDurum != SiparisDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: gorev yalniz Olusturuldu/Atandi " +
                    $"siparis icin acilir (currentState={kilitDurum}).");
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = TeslimatGorevi.BekleyenOlustur(isletmeId, siparisId, simdi);
            baglam.TeslimatGorevleri.Add(gorev);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_gorev_siparis_aktif"))
        {
            // Aktif-gorev yarisi kaybedeni: kazanan gorevi replay et.
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            var sahiplenen = await AktifGorevGetirAsync(isletmeId, siparisId, iptal);
            if (sahiplenen is null)
            {
                throw;
            }

            return sahiplenen;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Atomic claim — turetilmis anahtar atama:{gorevId}: ayni goreve ayni
    // (kurye, arac) ikinci kez istenirse replay; farkli atama ATAMA_CAKISMA.
    public async Task<TeslimatGorevi> GorevAtaAsync(
        Guid isletmeId,
        Guid gorevId,
        Guid kuryeId,
        Guid aracId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Gorev satirini FOR UPDATE kilitle — eszamanli atama cagrilari
            // burada serilestirilir.
            Guid? kilitKurye = null;
            Guid? kilitArac = null;
            string? kilitDurum = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, kurye_id, arac_id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitKurye = okuyucu.IsDBNull(1) ? null : okuyucu.GetGuid(1);
                    kilitArac = okuyucu.IsDBNull(2) ? null : okuyucu.GetGuid(2);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum != GorevDurumu.Bekliyor.ToString())
            {
                if (kilitDurum == GorevDurumu.Atandi.ToString() &&
                    kilitKurye == kuryeId && kilitArac == aracId)
                {
                    await islem.CommitAsync(iptal);
                    // EF CurrentTransaction kaynagini temizle — aksi halde
                    // sonraki sorgular tamamlanmis tx'e komut baglar.
                    await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                    return await baglam.TeslimatGorevleri
                        .AsNoTracking()
                        .SingleAsync(g => g.Id == gorevId, iptal);
                }

                throw new InvalidOperationException(
                    $"ATAMA_CAKISMA: gorev zaten {kilitDurum} durumunda " +
                    $"(currentState={kilitDurum}).");
            }

            // Gerekli yuk: kalem miktari x tup turu kapasitesi toplami —
            // uygunluk sorgusunun girdisi ve gorev snapshot'i.
            decimal gerekliKapasite;
            await using (var yukKomut = new NpgsqlCommand(
                "SELECT coalesce(sum(k.miktar * t.kapasite_kg), 0) " +
                "FROM tup.teslimat_gorev g " +
                "JOIN tup.siparis_kalemi k ON k.isletme_id = g.isletme_id " +
                "AND k.siparis_id = g.siparis_id " +
                "JOIN tup.tup_turu t ON t.isletme_id = k.isletme_id " +
                "AND t.id = k.tup_turu_id " +
                "WHERE g.isletme_id = @i AND g.id = @g",
                baglanti,
                islem))
            {
                yukKomut.Parameters.AddWithValue("@i", isletmeId);
                yukKomut.Parameters.AddWithValue("@g", gorevId);
                gerekliKapasite = Convert.ToDecimal(
                    await yukKomut.ExecuteScalarAsync(iptal),
                    System.Globalization.CultureInfo.InvariantCulture);
            }

            var uygunluk = await aracUygunluk.UygunlukSorgulaAsync(
                baglanti, islem, isletmeId, kuryeId, aracId, gerekliKapasite, iptal);
            if (!uygunluk.Uygun)
            {
                throw new InvalidOperationException(
                    $"FILO_UYGUNSUZ: {uygunluk.NedenKodu}.");
            }

            // Arac stok lokasyonu snapshot'i (Inventory salt-okunur) —
            // yukleme/teslimat hareketleri bu id'yi kullanir.
            Guid aracLokasyonId;
            await using (var lokKomut = new NpgsqlCommand(
                "SELECT id FROM tup.stok_lokasyon " +
                "WHERE isletme_id = @i AND arac_id = @a AND turu = 'Arac' " +
                "AND pasiflestirme_zamani IS NULL",
                baglanti,
                islem))
            {
                lokKomut.Parameters.AddWithValue("@i", isletmeId);
                lokKomut.Parameters.AddWithValue("@a", aracId);
                var bulunan = await lokKomut.ExecuteScalarAsync(iptal);
                if (bulunan is null)
                {
                    throw new InvalidOperationException(
                        $"ARAC_LOKASYON_YOK: arac {aracId} icin aktif arac " +
                        "stok lokasyonu bulunamadi.");
                }

                aracLokasyonId = (Guid)bulunan;
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(g => g.Id == gorevId, iptal);
            var siparis = await baglam.Siparisler.SingleAsync(
                s => s.IsletmeId == isletmeId && s.Id == gorev.SiparisId, iptal);
            gorev.Ata(kuryeId, aracId, aracLokasyonId, gerekliKapasite, simdi);
            // Gorev Atandi olunca siparis de Atandi olur — ayni commit.
            // Yeniden-dispatch'te (onceki gorev iptal, TBP-137) siparis
            // zaten Atandi'dadir — kapali kumede Atandi->Atandi yoktur,
            // tekrar cagrilmasi replay olarak okunur.
            if (siparis.Durum != SiparisDurumu.Atandi)
            {
                siparis.DurumDegistir(SiparisDurumu.Atandi, simdi);
            }
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch (DbUpdateException hata) when (
            UniqueIhlaliMi(hata, "ux_gorev_kurye_aktif") ||
            UniqueIhlaliMi(hata, "ux_gorev_arac_aktif"))
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            baglam.ChangeTracker.Clear();
            throw new InvalidOperationException(
                "ATAMA_CAKISMA: kurye veya arac uzerinde baska aktif gorev var.");
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Yukle adimi (sozlesme 2.5): gorev Atandi'da kalir — fiziksel
    // yukleme tamamlaninca teslimat Planlandi->Yuklendi ve her siparis
    // kalemi icin depo->arac DepodanAraca hareketi ayni tx'te yazilir.
    // Yetersiz depo stogu stok_bakiye kisitiyla tx'i rollback eder —
    // kismi yukleme kalamaz. Teslimat zaten Yuklendi ise ikinci cagri
    // kararli replay'dir (hareket yeniden yazilmaz); Yolda ve otesi
    // TESLIMAT_DURUM ret kodu verir.
    public async Task<TeslimatOzet> GorevYukleAsync(
        Guid isletmeId,
        Guid gorevId,
        Guid depoLokasyonId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Gorev kilidi + atama snapshot'i (siparis, arac lokasyonu)
            // ayni okumada alinir.
            string? kilitDurum = null;
            Guid? kilitSiparis = null;
            Guid? kilitAracLokasyon = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, siparis_id, arac_lokasyon_id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitSiparis = okuyucu.GetGuid(1);
                    kilitAracLokasyon = okuyucu.IsDBNull(2) ? null : okuyucu.GetGuid(2);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum != GorevDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"GOREV_DURUM: yukleme yalniz Atandi gorev icin yapilir " +
                    $"(currentState={kilitDurum}).");
            }

            var ozet = await teslimat.TeslimatiBaslatAsync(
                baglanti, islem, isletmeId, kilitSiparis!.Value, gorevId, simdi, iptal);

            if (ozet.Durum == TeslimatDurumuAdi.Planlandi)
            {
                await baglam.Database.UseTransactionAsync(islem, iptal);
                var kalemler = await baglam.SiparisKalemleri
                    .AsNoTracking()
                    .Where(k => k.IsletmeId == isletmeId && k.SiparisId == ozet.SiparisId)
                    .OrderBy(k => k.Sira)
                    .Select(k => new { k.TupTuruId, k.Miktar, k.Sira })
                    .ToListAsync(iptal);

                foreach (var kalem in kalemler)
                {
                    await stokHareket.YuklemeYazAsync(
                        baglanti,
                        islem,
                        isletmeId,
                        kalem.TupTuruId,
                        depoLokasyonId,
                        kilitAracLokasyon!.Value,
                        doluMu: true,
                        kalem.Miktar,
                        $"yukle:{ozet.Id}:{kalem.Sira}",
                        iptal);
                }

                ozet = await teslimat.YuklemeyiTamamlaAsync(
                    baglanti, islem, isletmeId, ozet.Id, simdi, iptal);
            }
            else if (ozet.Durum != TeslimatDurumuAdi.Yuklendi)
            {
                // Yolda/TeslimEdildi/Basarisiz — yukleme penceresi kapali.
                throw new InvalidOperationException(
                    $"TESLIMAT_DURUM: {ozet.Durum} durumundaki teslimat icin " +
                    "yukleme yapilamaz (currentState=" + ozet.Durum + ").");
            }

            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Bosaltma (sozlesme 2.5): fiziksel arac->depo AractanDepoya
    // hareketleri yazar — gorev/teslimat durum degisikligi uretmez;
    // gorev/teslimat kapanisi iade-kapanis akisinin (TBP-138) isidir.
    // bosaltmaNo ayni gorev icin tekrarlanan fiziksel bosaltmalari
    // birbirinden ayirir; ayni (gorev, bosaltmaNo) ikinci kez
    // gonderilirse hareket anahtari unique ihlali BOSALT_CAKISMA'ya
    // cevrilir — sessiz tekrar yazim yoktur.
    public async Task GorevBosaltAsync(
        Guid isletmeId,
        Guid gorevId,
        Guid depoLokasyonId,
        int bosaltmaNo,
        IReadOnlyList<BosaltmaKalemiGirdisi> kalemler,
        CancellationToken iptal = default)
    {
        if (kalemler.Count == 0)
        {
            throw new ArgumentException(
                "BOSALT_KALEM: bosaltma en az bir kalem gerektirir.", nameof(kalemler));
        }

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            string? kilitDurum = null;
            Guid? kilitAracLokasyon = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, arac_lokasyon_id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitAracLokasyon = okuyucu.IsDBNull(1) ? null : okuyucu.GetGuid(1);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum != GorevDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"GOREV_DURUM: bosaltma yalniz Atandi gorev icin yapilir " +
                    $"(currentState={kilitDurum}).");
            }

            for (var sira = 0; sira < kalemler.Count; sira++)
            {
                var kalem = kalemler[sira];
                await stokHareket.BosaltmaYazAsync(
                    baglanti,
                    islem,
                    isletmeId,
                    kalem.TupTuruId,
                    kilitAracLokasyon!.Value,
                    depoLokasyonId,
                    kalem.DoluMu,
                    kalem.Miktar,
                    $"bosalt:{gorevId}:{bosaltmaNo}:{sira + 1}",
                    iptal);
            }

            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
        }
        catch (DbUpdateException hata) when (
            hata.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw new InvalidOperationException(
                $"BOSALT_CAKISMA: gorev {gorevId} bosaltma {bosaltmaNo} " +
                "hareket anahtariyla zaten yazildi.");
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // IadeKapat adimi (TBP-138 / sozlesme 2.5 + SOT-DEL-002): arac-
    // turu donus/sayim kapanisi. Tek tx'te: gorev FOR UPDATE (terminal
    // ve iade-kapansiz beklenir) -> arac lokasyonunda iade sayim
    // tutanagi (sayilan != sistem farklari; duzeltme hareketleri
    // SOT-INV-004 sayim onay/uygula akisiyla ayri giderilir) -> her
    // sayilan kalem icin AractanDepoya hareketi
    // ('iade:{gorevId}:{sira}') -> teslimat iade kapanisi (varsa) ->
    // gorev iade kapanisi, ayni commit. Gorev zaten iade-kapanmissa
    // kararli replay doner; hareket anahtarlari deterministik
    // oldugundan ikinci yazim zaten veri katmaninda reddedilir.
    // Sayilan bakiyeyi asarsa ck_bakiye_miktar cagrani rollback eder —
    // defterin bilmedigi fazla stok once Inventory sayim/duzeltme
    // akisiyla normalize edilir.
    public async Task<TeslimatGorevi> GorevIadeKapatAsync(
        Guid isletmeId,
        Guid gorevId,
        Guid depoLokasyonId,
        IReadOnlyList<IadeKalemiGirdisi> iadeKalemler,
        string? gerekce,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(iadeKalemler);
        if (iadeKalemler.Any(kalem => kalem.SayilanMiktar < 0))
        {
            throw new ArgumentException(
                "IADE_KALEM: sayilan miktar negatif olamaz.", nameof(iadeKalemler));
        }

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            string? kilitDurum;
            Guid? kilitAracLokasyon;
            DateTimeOffset? kilitIadeKapanis;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, arac_lokasyon_id, iade_kapanis_zamani " +
                "FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitAracLokasyon = okuyucu.IsDBNull(1) ? null : okuyucu.GetGuid(1);
                    kilitIadeKapanis = okuyucu.IsDBNull(2)
                        ? null
                        : okuyucu.GetDateTime(2);
                }
                else
                {
                    kilitDurum = null;
                    kilitAracLokasyon = null;
                    kilitIadeKapanis = null;
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitIadeKapanis is not null)
            {
                // Iade kapanisi replay'i — tek mantiksal sonuc uretildi.
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return await baglam.TeslimatGorevleri
                    .AsNoTracking()
                    .SingleAsync(g => g.Id == gorevId, iptal);
            }

            if (kilitDurum is nameof(GorevDurumu.Bekliyor)
                or nameof(GorevDurumu.Atandi))
            {
                throw new InvalidOperationException(
                    $"GOREV_DURUM: iade kapanisi yalniz terminal gorev icin " +
                    $"yapilir (currentState={kilitDurum}).");
            }

            if (iadeKalemler.Count > 0)
            {
                if (kilitAracLokasyon is null)
                {
                    throw new InvalidOperationException(
                        "IADE_ARAC: iade kalemi olan gorevde arac lokasyon " +
                        "snapshot'i yok — gorev hic atanmamis.");
                }

                // Sayim tutanagi hareketlerden once acilir — sistem
                // snapshot'i donus oncesi arac bakiyesini yakalar;
                // fark duzeltmesi sayim onay/uygula akisina aittir.
                await iadeSayim.IadeSayimiKaydetAsync(
                    baglanti,
                    islem,
                    isletmeId,
                    kilitAracLokasyon.Value,
                    iadeKalemler
                        .Select(kalem => new IStokSayimSozlesmesi.IadeSayimKalemi(
                            kalem.TupTuruId, kalem.DoluMu, kalem.SayilanMiktar))
                        .ToList(),
                    gerekce,
                    iptal);

                for (var sira = 0; sira < iadeKalemler.Count; sira++)
                {
                    var kalem = iadeKalemler[sira];
                    // Sifir sayilan kalem fiziksel transfer uretmez ama
                    // sayim kaydinda kalir — eksik stok farki tutanaga
                    // yazilir, hareket defteri 0 miktar reddeder.
                    if (kalem.SayilanMiktar == 0)
                    {
                        continue;
                    }

                    await stokHareket.BosaltmaYazAsync(
                        baglanti,
                        islem,
                        isletmeId,
                        kalem.TupTuruId,
                        kilitAracLokasyon.Value,
                        depoLokasyonId,
                        kalem.DoluMu,
                        kalem.SayilanMiktar,
                        $"iade:{gorevId}:{sira + 1}",
                        iptal);
                }
            }

            await teslimat.IadeKapatAsync(
                baglanti, islem, isletmeId, gorevId, simdi, iptal);

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(
                g => g.IsletmeId == isletmeId && g.Id == gorevId, iptal);
            gorev.IadeyiKapat(simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch (DbUpdateException hata) when (
            hata.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
            })
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw new InvalidOperationException(
                $"IADE_CAKISMA: gorev {gorevId} iade hareket anahtariyla " +
                "zaten yazildi.");
        }
        catch (DbUpdateException hata) when (
            hata.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.CheckViolation,
            })
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw new InvalidOperationException(
                $"IADE_STOK: gorev {gorevId} iadesinde arac bakiyesi " +
                "sayilandan az — fazla stok once sayim/duzeltme " +
                "akisiyla normalize edilir.");
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // YolaCik adimi (TBP-134 / sozlesme 2.1/2.3): gorev Atandi'da
    // kalir — kurye yola ciktiginda teslimat Yuklendi->Yolda, aktif
    // deneme Acik->Yolda ve siparis Atandi->Yolda ayni tx'te gecer
    // (sozlesme 2.1: Yolda gecisi TeslimSonucuBildir semantigiyle).
    // Teslimat+siparis zaten Yolda ise replay no-op; Yolda'daki
    // teslimatta Acik deneme varsa (TBP-137 retry sonrasi) deneme
    // Yolda yapilir ve siparis tarafi replay okunur.
    public async Task<TeslimatOzet> GorevYolaCikAsync(
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            string? kilitDurum = null;
            Guid? kilitSiparis = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, siparis_id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitSiparis = okuyucu.GetGuid(1);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum != GorevDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"GOREV_DURUM: yola cikis yalniz Atandi gorev icin yapilir " +
                    $"(currentState={kilitDurum}).");
            }

            var ozet = await teslimat.YolaCikAsync(
                baglanti, islem, isletmeId, gorevId, simdi, iptal);

            // Siparis FOR UPDATE — yola cikis sirasinda iptal yarisi
            // serilestirilir (sozlesme 2.1: Yolda'dayken iptal yok).
            string? siparisDurum;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum FROM tup.siparis " +
                "WHERE isletme_id = @i AND id = @s FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@s", kilitSiparis!.Value);
                siparisDurum = (string?)await kilitKomut.ExecuteScalarAsync(iptal);
            }

            if (siparisDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: siparis bulunamadi ({kilitSiparis.Value}).");
            }

            if (siparisDurum == SiparisDurumu.Atandi.ToString())
            {
                await baglam.Database.UseTransactionAsync(islem, iptal);
                var siparis = await baglam.Siparisler.SingleAsync(
                    s => s.IsletmeId == isletmeId && s.Id == kilitSiparis.Value, iptal);
                siparis.DurumDegistir(SiparisDurumu.Yolda, simdi);
                await baglam.SaveChangesAsync(iptal);
            }
            else if (siparisDurum != SiparisDurumu.Yolda.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: {siparisDurum} durumundaki siparis icin " +
                    $"yola cikis yapilamaz (currentState={siparisDurum}).");
            }

            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // TeslimEt adimi (TBP-135 / sozlesme 2.4): tek-tx tamamlama.
    // Adim sirasi sozlesmeyle bire bir: gorev FOR UPDATE (Atandi,
    // Tamamlandi -> replay) -> siparis FOR UPDATE (Yolda) -> her kalem
    // icin AractanMusteriyeTeslim + alinan bos icin MusteridenBosAlim
    // -> emanet sarti -> teslimat+deneme TeslimEdildi + kanit ->
    // siparis TeslimEdildi + gorev Tamamlandi. Kismi commit yok.
    // Tahsilat satiri girdisi: kurye tarafindan kapida tahsil edilen
    // tutarlar (Nakit/Kart/Banka ayirmi kasa defer'i — hepsi Alacak
    // etkisi tasir; sozlesme 5). Siparis toplami her zaman BRUT Borc
    // yazilir; tahsilatlar yalniz Alacak tarafini verir.
    public async Task<TeslimatOzet> GorevTeslimEtAsync(
        Guid isletmeId,
        Guid gorevId,
        IReadOnlyList<TeslimKalemiGirdisi> kalemler,
        IReadOnlyList<CariTahsilatSatiri>? tahsilatlar,
        string? teslimNotu,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            string? kilitDurum = null;
            Guid? kilitSiparis = null;
            Guid? kilitAracLok = null;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, siparis_id, arac_lokasyon_id " +
                "FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    kilitDurum = okuyucu.GetString(0);
                    kilitSiparis = okuyucu.GetGuid(1);
                    kilitAracLok = okuyucu.IsDBNull(2) ? null : okuyucu.GetGuid(2);
                }
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum == GorevDurumu.Tamamlandi.ToString())
            {
                // TeslimEt replay'i — tum etki tek commit'le yazilmisti;
                // ikinci cagri sahip ozetini degistirmeden dondurur.
                var replay = await teslimat.TeslimatGetirByGorevAsync(
                    baglanti, islem, isletmeId, gorevId, iptal);
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return replay;
            }

            if (kilitDurum != GorevDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"GOREV_DURUM: teslim yalniz Atandi gorev icin yapilir " +
                    $"(currentState={kilitDurum}).");
            }

            if (kilitAracLok is null)
            {
                throw new InvalidOperationException(
                    $"ARAC_LOKASYON: gorev {gorevId} icin arac stok " +
                    "lokasyonu snapshot'i eksik — gorev atanmadan teslim " +
                    "edilemez.");
            }

            // Siparis FOR UPDATE — sozlesme 2.4 adim 1 (Yolda beklenir).
            string? siparisDurum = null;
            Guid? musteriId = null;
            Guid? musteriLok = null;
            string? belgeNo = null;
            decimal tahminiToplam = 0m;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum, musteri_id, musteri_lokasyon_id, " +
                "belge_no, tahmini_toplam " +
                "FROM tup.siparis " +
                "WHERE isletme_id = @i AND id = @s FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@s", kilitSiparis!.Value);
                await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
                if (await okuyucu.ReadAsync(iptal))
                {
                    siparisDurum = okuyucu.GetString(0);
                    musteriId = okuyucu.GetGuid(1);
                    musteriLok = okuyucu.GetGuid(2);
                    belgeNo = okuyucu.GetString(3);
                    tahminiToplam = okuyucu.GetDecimal(4);
                }
            }

            if (siparisDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: siparis bulunamadi ({kilitSiparis.Value}).");
            }

            if (siparisDurum != SiparisDurumu.Yolda.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: {siparisDurum} durumundaki siparis " +
                    $"teslim edilemez (currentState={siparisDurum}).");
            }

            // Siparis kalemleri — hareket parametreleri ve beklenen
            // bos sinirinin kaynagi.
            var kalemSatirlar = new List<(int Sira, Guid TupTuruId, int Miktar)>();
            await using (var kalemKomut = new NpgsqlCommand(
                "SELECT sira, tup_turu_id, miktar FROM tup.siparis_kalemi " +
                "WHERE isletme_id = @i AND siparis_id = @s ORDER BY sira",
                baglanti,
                islem))
            {
                kalemKomut.Parameters.AddWithValue("@i", isletmeId);
                kalemKomut.Parameters.AddWithValue("@s", kilitSiparis.Value);
                await using var okuyucu = await kalemKomut.ExecuteReaderAsync(iptal);
                while (await okuyucu.ReadAsync(iptal))
                {
                    kalemSatirlar.Add(
                        (okuyucu.GetInt32(0), okuyucu.GetGuid(1), okuyucu.GetInt32(2)));
                }
            }

            // Kalemsiz siparis domain seviyede yaratilamaz; yine de
            // satir bozulmasina karsi teslim kapanisi savunma ret'iyle
            // kapanir (kalemsiz teslim hareket ve emanet uretmeden
            // basariya yazilamaz).
            if (kalemSatirlar.Count == 0)
            {
                throw new InvalidOperationException(
                    "SIPARIS_KALEM: siparisin hic kalemi yok — kalemsiz " +
                    "teslim kapatilamaz.");
            }

            // Girdi kapsami: girdi kumesi siparis kalem kumesiyle bire
            // bir eslesmelidir — eksik kayit kismi teslim, fazla kayit
            // sessizce yutulan veri uretir (ikisi de SIPARIS_KALEM).
            // Sozluk elle kurulur: ToDictionary'nin ham ArgumentException'i
            // kararli ret kodu degildir (hata modeli, standart 8).
            var girdi = new Dictionary<int, TeslimKalemiGirdisi>(kalemler.Count);
            foreach (var satir in kalemler)
            {
                if (!girdi.TryAdd(satir.KalemSira, satir))
                {
                    throw new InvalidOperationException(
                        "SIPARIS_KALEM: ayni kalem sirasi icin birden fazla " +
                        "teslim girdisi verildi.");
                }
            }

            if (girdi.Count != kalemSatirlar.Count)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_KALEM: teslim girdisi {girdi.Count} kayit iceriyor " +
                    $"ama siparis {kalemSatirlar.Count} kalem tasiyor — girdi " +
                    "kumesi kalem kumesiyle bire bir eslesmelidir.");
            }

            foreach (var kalem in kalemSatirlar)
            {
                if (!girdi.TryGetValue(kalem.Sira, out var satir))
                {
                    throw new InvalidOperationException(
                        $"SIPARIS_KALEM: kalem {kalem.Sira} icin teslim " +
                        "girdisi eksik — her kalem tek kayit gerektirir.");
                }

                if (satir.AlinanBos < 0 || satir.AlinanBos > kalem.Miktar)
                {
                    throw new InvalidOperationException(
                        $"SIPARIS_KALEM: kalem {kalem.Sira} alinan bos " +
                        $"{satir.AlinanBos} beklenen sinirin disinda " +
                        $"(0..{kalem.Miktar}).");
                }

                // Depozito sarti hareket yazimindan once sinirlanir —
                // negatif tutar domain validasyonuna dusene kadar
                // gereksiz yan etki uretmemeli.
                if (satir.DepozitoBirimTutari < 0)
                {
                    throw new InvalidOperationException(
                        $"SIPARIS_KALEM: kalem {kalem.Sira} depozito birim " +
                        $"tutari {satir.DepozitoBirimTutari} negatif olamaz.");
                }
            }

            var teslimatOzet = await teslimat.TeslimatGetirByGorevAsync(
                baglanti, islem, isletmeId, gorevId, iptal);

            // Envanter adimi (sozlesme 2.4 adim 2): dolu teslim arac->
            // musteri; alinan bos musteri->arac. Lokasyon id'leri gorev/
            // siparis snapshot'indan gelir.
            var alinanToplam = 0;
            foreach (var kalem in kalemSatirlar)
            {
                var satir = girdi[kalem.Sira];
                await stokHareket.TeslimYazAsync(
                    baglanti, islem, isletmeId, kalem.TupTuruId,
                    kilitAracLok.Value, musteriLok!.Value, kalem.Miktar,
                    $"teslim:{teslimatOzet.Id}:{kalem.Sira}", iptal);
                if (satir.AlinanBos > 0)
                {
                    await stokHareket.BosIadeYazAsync(
                        baglanti, islem, isletmeId, kalem.TupTuruId,
                        musteriLok.Value, kilitAracLok.Value, satir.AlinanBos,
                        $"teslim-bos:{teslimatOzet.Id}:{kalem.Sira}", iptal);
                    alinanToplam += satir.AlinanBos;
                }
            }

            // Emanet adimi (sozlesme 2.4 adim 3): depozito sarti
            // kalemin girdisi olarak son anlasmaya islenir — satis ile
            // ayni kural (0 = depozitosuz, iliski kaydi yine acilir).
            foreach (var kalem in kalemSatirlar)
            {
                await emanet.EmanetIsleAsync(
                    baglanti, islem, isletmeId, musteriId!.Value,
                    kalem.TupTuruId, girdi[kalem.Sira].DepozitoBirimTutari,
                    simdi, iptal);
            }

            // Tahsilat adimi (sozlesme 2.4 adim 4): siparis toplami
            // pozitifse cari posting zorunludur — teslim edilen mal
            // musteriye her zaman BRUT Borc yazilir; kurye tahsilatlari
            // Alacak etkisi verir. Sifir-toplamli sipariste posting
            // uretilmez. Limit politikasi Tenant Operations ayarindan
            // ayni tx'te okunur; ayar yoksa kisitli varsayilan
            // (fail-closed) uygulanir.
            if (tahminiToplam > 0)
            {
                var krediOnayZorunlu = await KrediLimitAyariOkuAsync(
                    baglanti, islem, isletmeId, iptal);
                await teslimatTahsilat.TeslimatTahsilatYazAsync(
                    baglanti, islem, isletmeId, musteriId!.Value,
                    teslimatOzet.Id, belgeNo!, tahminiToplam,
                    tahsilatlar ?? [], krediOnayZorunlu, simdi, iptal);
            }

            // Teslimat + deneme kapanisi (sozlesme 2.4 adim 5).
            var ozet = await teslimat.TeslimEtAsync(
                baglanti, islem, isletmeId, gorevId, alinanToplam,
                teslimNotu, simdi, iptal);

            // Orders kapanisi (sozlesme 2.4 adim 6): siparis Yolda->
            // TeslimEdildi, gorev Atandi->Tamamlandi ayni tx'te.
            await baglam.Database.UseTransactionAsync(islem, iptal);
            var siparis = await baglam.Siparisler.SingleAsync(
                s => s.IsletmeId == isletmeId && s.Id == kilitSiparis.Value, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(
                g => g.IsletmeId == isletmeId && g.Id == gorevId, iptal);
            siparis.DurumDegistir(SiparisDurumu.TeslimEdildi, simdi);
            gorev.DurumDegistir(GorevDurumu.Tamamlandi, simdi);
            await baglam.SaveChangesAsync(iptal);

            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // BasarisizBildir adimi (TBP-137 / sozlesme 2.3): kurye sahadan
    // basarisizligi bildirir — yalniz aktif deneme Basarisiz + kapali
    // kume neden kodu yazilir. Tek tx'te gorev FOR UPDATE (Atandi)
    // + Delivery BasarisizBildir; gorev Atandi'da ve siparis Yolda'da
    // kalir, stok hareketi/sonuc bildirimi yoktur.
    public async Task<TeslimatOzet> GorevBasarisizBildirAsync(
        Guid isletmeId,
        Guid gorevId,
        string nedenKodu,
        string? notMetni,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            await GorevAtandiKilitleAsync(baglanti, islem, isletmeId, gorevId, iptal);
            var ozet = await teslimat.BasarisizBildirAsync(
                baglanti, islem, isletmeId, gorevId, nedenKodu, notMetni, simdi, iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // DenemeTekrarla adimi (TBP-137 / sozlesme 2.3): basarisiz denemeden
    // sonra ayni teslimat altinda yeni deneme Acik acilir — teslimat
    // Yolda'da kalmalidir ve aktif deneme olmamalidir. Gorev ve siparis
    // degismez; yeni deneme YolaCik/TeslimEt/BasarisizBildir akisini
    // bastan izler.
    public async Task<TeslimatOzet> GorevDenemeTekrarlaAsync(
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            await GorevAtandiKilitleAsync(baglanti, islem, isletmeId, gorevId, iptal);
            var ozet = await teslimat.DenemeTekrarlaAsync(
                baglanti, islem, isletmeId, gorevId, simdi, iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // TeslimatiKapat adimi (TBP-137 / sozlesme 2.3): "vazgec/tekrar
    // denenmeyecek" is karari — tek tx'te teslimat Basarisiz +
    // siparis FOR UPDATE Basarisiz + gorev Basarisiz
    // (TeslimSonucuBildir(Basarisiz) semantigi). Aktif deneme varken
    // kapama DENEME_AKTIF ile reddedilir. Fiziksel ters hareket bu
    // adimda yazilmaz — iade/arac-iade akisina aittir (TBP-138).
    public async Task<TeslimatOzet> GorevTeslimatiKapatAsync(
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            var kilitSiparis = await GorevAtandiKilitleAsync(
                baglanti, islem, isletmeId, gorevId, iptal);
            var ozet = await teslimat.TeslimatiKapatAsync(
                baglanti, islem, isletmeId, gorevId, simdi, iptal);

            // Siparis FOR UPDATE — iptal yarisi serilestirilir.
            var siparisDurum = await SiparisKilitleAsync(
                baglanti, islem, isletmeId, kilitSiparis, iptal);
            if (siparisDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: siparis bulunamadi ({kilitSiparis}).");
            }

            if (siparisDurum == SiparisDurumu.Basarisiz.ToString())
            {
                // Sonuc-bildir replay'i — uc taraf da terminale ulasmis.
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return ozet;
            }

            if (siparisDurum != SiparisDurumu.Yolda.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: {siparisDurum} durumundaki siparis " +
                    $"basarisiz kapatilamaz (currentState={siparisDurum}).");
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var siparis = await baglam.Siparisler.SingleAsync(
                s => s.IsletmeId == isletmeId && s.Id == kilitSiparis, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(
                g => g.IsletmeId == isletmeId && g.Id == gorevId, iptal);
            siparis.DurumDegistir(SiparisDurumu.Basarisiz, simdi);
            gorev.DurumDegistir(GorevDurumu.Basarisiz, simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return ozet;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // GorevIptal adimi (TBP-137 / sozlesme 2.2): gorev Bekliyor veya
    // Atandi'dan Iptal'a cekilir — kurye/arac aktif-gorev kisitlarindan
    // serbest kalir. Siparis ve teslimat denemesi etkilenmez: yeniden
    // dispatch'te teslimat gorev_id'si TeslimatiBaslat replay'inde yeni
    // goreve baglanir ve akis kaldigi yerden devam eder (sozlesme 3'teki
    // deneme iptal kaskadi siparis iptaline aittir). Teslimati Yolda
    // olan gorev iptal edilemez — teslimat once terminal yapilmalidir
    // (BasarisizBildir + TeslimatiKapat veya TeslimEt).
    public async Task<TeslimatGorevi> GorevIptalAsync(
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            string? kilitDurum;
            await using (var kilitKomut = new NpgsqlCommand(
                "SELECT durum FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                baglanti,
                islem))
            {
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId);
                kilitDurum = (string?)await kilitKomut.ExecuteScalarAsync(iptal);
            }

            if (kilitDurum is null)
            {
                throw new InvalidOperationException(
                    $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
            }

            if (kilitDurum == GorevDurumu.Iptal.ToString())
            {
                // Iptal replay'i — dogal anahtar tek mantiksal sonuc.
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return await baglam.TeslimatGorevleri
                    .AsNoTracking()
                    .SingleAsync(g => g.Id == gorevId, iptal);
            }

            // Teslimati Yolda olan gorev iptal edilemez — teslimat
            // sahipsiz kalir ve kapanis adimlari gorev Atandi
            // gerektirir; once BasarisizBildir+TeslimatiKapat veya
            // TeslimEt ile kapatilmalidir.
            try
            {
                var teslimatOzet = await teslimat.TeslimatGetirByGorevAsync(
                    baglanti, islem, isletmeId, gorevId, iptal);
                if (teslimatOzet.Durum == TeslimatDurumuAdi.Yolda)
                {
                    throw new InvalidOperationException(
                        "DENEME_AKTIF: yoldaki teslimati olan gorev iptal " +
                        "edilemez — once teslimat kapanisi yapilmalidir.");
                }
            }
            catch (InvalidOperationException hata) when (
                hata.Message.StartsWith("TESLIMAT_YOK", StringComparison.Ordinal))
            {
                // Teslimat henuz acilmamis (yukle oncesi) — iptal serbest.
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var gorev = await baglam.TeslimatGorevleri.SingleAsync(
                g => g.IsletmeId == isletmeId && g.Id == gorevId, iptal);
            gorev.DurumDegistir(GorevDurumu.Iptal, simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return gorev;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // SiparisIptal adimi (TBP-137 / sozlesme 2.1/3): siparis
    // Olusturuldu veya Atandi'dayken iptal edilir — Yolda'dan sonra
    // iptal yoktur. Tek tx'te: aktif gorev (varsa) FOR UPDATE ->
    // siparis FOR UPDATE -> acik deneme (varsa) IptalEdildi ->
    // gorev Iptal + siparis Iptal, ayni commit. Siparis zaten Iptal
    // ise kararli replay doner; Yolda ve sonrasi SIPARIS_DURUM ret.
    public async Task<Siparis> SiparisIptalAsync(
        Guid isletmeId,
        Guid siparisId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }

        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            // Once aktif gorev bulunur ve gorev->siparis kilit sirasi
            // TeslimEt'le ayni tutulur (kilit sirasi tersligi deadlock
            // riski tasir). Gorev sorgusu kilitsiz okunur — aktif-gorev
            // unique kisiti teklik garantiler.
            Guid? gorevId;
            await using (var gorevKomut = new NpgsqlCommand(
                "SELECT id FROM tup.teslimat_gorev " +
                "WHERE isletme_id = @i AND siparis_id = @s " +
                "AND durum IN ('Bekliyor', 'Atandi')",
                baglanti,
                islem))
            {
                gorevKomut.Parameters.AddWithValue("@i", isletmeId);
                gorevKomut.Parameters.AddWithValue("@s", siparisId);
                gorevId = (Guid?)await gorevKomut.ExecuteScalarAsync(iptal);
            }

            if (gorevId is not null)
            {
                await using var kilitKomut = new NpgsqlCommand(
                    "SELECT durum FROM tup.teslimat_gorev " +
                    "WHERE isletme_id = @i AND id = @g FOR UPDATE",
                    baglanti,
                    islem);
                kilitKomut.Parameters.AddWithValue("@i", isletmeId);
                kilitKomut.Parameters.AddWithValue("@g", gorevId.Value);
                await kilitKomut.ExecuteNonQueryAsync(iptal);
            }

            var siparisDurum = await SiparisKilitleAsync(
                baglanti, islem, isletmeId, siparisId, iptal);
            if (siparisDurum is null)
            {
                throw new InvalidOperationException(
                    $"SIPARIS_YOK: siparis bulunamadi ({siparisId}).");
            }

            if (siparisDurum == SiparisDurumu.Iptal.ToString())
            {
                // Iptal replay'i — tek mantiksal sonuc.
                await islem.CommitAsync(iptal);
                await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
                return await baglam.Siparisler
                    .AsNoTracking()
                    .SingleAsync(s => s.Id == siparisId, iptal);
            }

            if (siparisDurum != SiparisDurumu.Olusturuldu.ToString() &&
                siparisDurum != SiparisDurumu.Atandi.ToString())
            {
                throw new InvalidOperationException(
                    $"SIPARIS_DURUM: {siparisDurum} durumundaki siparis " +
                    $"iptal edilemez (currentState={siparisDurum}).");
            }

            if (gorevId is not null)
            {
                await teslimat.DenemeIptalEtAsync(
                    baglanti, islem, isletmeId, gorevId.Value, simdi, iptal);
            }

            await baglam.Database.UseTransactionAsync(islem, iptal);
            var siparis = await baglam.Siparisler.SingleAsync(
                s => s.IsletmeId == isletmeId && s.Id == siparisId, iptal);
            if (gorevId is not null)
            {
                var gorev = await baglam.TeslimatGorevleri.SingleAsync(
                    g => g.IsletmeId == isletmeId && g.Id == gorevId.Value, iptal);
                gorev.DurumDegistir(GorevDurumu.Iptal, simdi);
            }

            siparis.DurumDegistir(SiparisDurumu.Iptal, simdi);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return siparis;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Gorev FOR UPDATE kilitleri icin ortak yardimci: Atandi durumu
    // disindaki gorev GOREV_DURUM ret kodu uretir; gorev yoksa
    // GOREV_YOK. Kilitli gorevin siparis kimligini dondurur.
    private static async Task<Guid> GorevAtandiKilitleAsync(
        NpgsqlConnection baglanti,
        NpgsqlTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        CancellationToken iptal)
    {
        string? kilitDurum = null;
        Guid? kilitSiparis = null;
        await using (var kilitKomut = new NpgsqlCommand(
            "SELECT durum, siparis_id FROM tup.teslimat_gorev " +
            "WHERE isletme_id = @i AND id = @g FOR UPDATE",
            baglanti,
            islem))
        {
            kilitKomut.Parameters.AddWithValue("@i", isletmeId);
            kilitKomut.Parameters.AddWithValue("@g", gorevId);
            await using var okuyucu = await kilitKomut.ExecuteReaderAsync(iptal);
            if (await okuyucu.ReadAsync(iptal))
            {
                kilitDurum = okuyucu.GetString(0);
                kilitSiparis = okuyucu.GetGuid(1);
            }
        }

        if (kilitDurum is null)
        {
            throw new InvalidOperationException(
                $"GOREV_YOK: aktif gorev bulunamadi ({gorevId}).");
        }

        if (kilitDurum != GorevDurumu.Atandi.ToString())
        {
            throw new InvalidOperationException(
                $"GOREV_DURUM: {kilitDurum} durumundaki gorev icin bu " +
                $"adim yapilamaz (currentState={kilitDurum}).");
        }

        return kilitSiparis!.Value;
    }

    // Siparis satirini FOR UPDATE kilitler ve durumunu dondurur;
    // satir yoksa null.
    private static async Task<string?> SiparisKilitleAsync(
        NpgsqlConnection baglanti,
        NpgsqlTransaction islem,
        Guid isletmeId,
        Guid siparisId,
        CancellationToken iptal)
    {
        await using var kilitKomut = new NpgsqlCommand(
            "SELECT durum FROM tup.siparis " +
            "WHERE isletme_id = @i AND id = @s FOR UPDATE",
            baglanti,
            islem);
        kilitKomut.Parameters.AddWithValue("@i", isletmeId);
        kilitKomut.Parameters.AddWithValue("@s", siparisId);
        return (string?)await kilitKomut.ExecuteScalarAsync(iptal);
    }

    // Teslimat tahsilatinin kredi politikasi — Tenant Operations'in
    // isletme ayarini cagiranin conn+tx'i icinde tek sorguda okur
    // (SatisServisi.IsletmeAyarlariOkuAsync kalibi); ayar satiri yoksa
    // kisitli varsayilan doner — fail-closed.
    private static async Task<bool> KrediLimitAyariOkuAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT kredi_limit_asimi_yonetici_onayi_zorunlu " +
            "FROM tup.isletme_operasyon_ayarlari WHERE isletme_id = @isletme",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("isletme", isletmeId);
        var deger = await komut.ExecuteScalarAsync(iptal);
        return deger is not bool flag || flag;
    }

    private static class TeslimatDurumuAdi
    {
        public const string Planlandi = "Planlandi";

        public const string Yuklendi = "Yuklendi";

        public const string Yolda = "Yolda";
    }

    private async Task<TeslimatGorevi?> AktifGorevGetirAsync(
        Guid isletmeId, Guid siparisId, CancellationToken iptal) =>
        await baglam.TeslimatGorevleri
            .AsNoTracking()
            .SingleOrDefaultAsync(
                g => g.IsletmeId == isletmeId && g.SiparisId == siparisId &&
                     (g.Durum == GorevDurumu.Bekliyor || g.Durum == GorevDurumu.Atandi),
                iptal);

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisit) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains(kisit) == true || pg.Message.Contains(kisit));
}
