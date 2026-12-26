using System.Data.Common;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Delivery.Domain;
using TupBayiProje.Moduller.Delivery.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-133 / sozlesme 1/2.3/2.5: ITeslimatSozlesmesi implementasyonu.
// Her cagrida baglam cagiranin baglantisi uzerine kurulur ve verilen
// transaction'a enlist edilir — sahip yazilari cagiranin tek commit
// sinirina katilir (StokHareketSozlesmeUyarlayici kalibi).
public sealed class TeslimatSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ITeslimatSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<TeslimatOzet> TeslimatiBaslatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid siparisId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.Teslimatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.SiparisId == siparisId, iptal);
        if (mevcut is not null)
        {
            // Yeniden-dispatch (TBP-137): iptal edilen gorevin teslimati
            // yeni goreve baglanir — deneme kayitlari ve durum korunur;
            // terminal teslimat domain gorev kuraliyla degismez.
            if (mevcut.GorevId != gorevId)
            {
                mevcut.GoreveYenidenBagla(gorevId);
                await baglam.SaveChangesAsync(iptal);
            }

            return Ozetle(mevcut);
        }

        var teslimat = Teslimat.PlanlandiOlustur(isletmeId, siparisId, gorevId, simdi);
        // Ilk deneme teslimatla birlikte Acik acilir — teslimat her
        // zaman en az bir deneme tasir (sozlesme 2.3; retry TBP-137'de
        // yeni sira ile acilir).
        teslimat.DenemeAc(simdi);
        baglam.Teslimatlar.Add(teslimat);
        try
        {
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_teslimat_siparis"))
        {
            // Eszamanli baslatma yarisi kaybedeni: kazanan teslimati
            // replay et (teslimat:{siparisId} tek mantiksal kayit).
            baglam.ChangeTracker.Clear();
            var sahiplenen = await baglam.Teslimatlar
                .AsNoTracking()
                .SingleAsync(
                    t => t.IsletmeId == isletmeId && t.SiparisId == siparisId, iptal);
            return Ozetle(sahiplenen);
        }

        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> YuklemeyiTamamlaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid teslimatId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.Id == teslimatId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: teslimat bulunamadi ({teslimatId}).");
        }

        if (teslimat.Durum == TeslimatDurumu.Yuklendi)
        {
            // Yukle replay'i — durum bariyeri replay olarak okunur;
            // ikinci yazim no-op degil kararli replay sonucudur.
            return Ozetle(teslimat);
        }

        teslimat.DurumDegistir(TeslimatDurumu.Yuklendi, simdi);
        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> YolaCikAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        var deneme = teslimat.AktifDeneme();
        if (teslimat.Durum == TeslimatDurumu.Yolda &&
            deneme?.Durum == DenemeDurumu.Yolda)
        {
            // YolaCik replay'i — teslimat ve deneme zaten Yolda;
            // ikinci yazim no-op degil kararli replay sonucudur.
            return Ozetle(teslimat);
        }

        if (deneme is null &&
            teslimat.Durum is TeslimatDurumu.Yuklendi or TeslimatDurumu.Yolda)
        {
            // Basarisiz denemeden sonra DenemeTekrarla (TBP-137) olmadan
            // yola cikilamaz.
            throw new InvalidOperationException(
                $"DENEME_YOK: teslimat {teslimat.Id} icin acik deneme " +
                "bulunamadi — once yeni deneme acilmalidir.");
        }

        if (teslimat.Durum == TeslimatDurumu.Yuklendi)
        {
            deneme!.DurumDegistir(DenemeDurumu.Yolda, simdi);
            teslimat.DurumDegistir(TeslimatDurumu.Yolda, simdi);
        }
        else if (teslimat.Durum == TeslimatDurumu.Yolda)
        {
            // Teslimat zaten Yolda ama deneme Acik — DenemeTekrarla
            // sonrasi yeni denemenin yola cikisi (teslimat sabit kalir).
            deneme!.DurumDegistir(DenemeDurumu.Yolda, simdi);
        }
        else
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {teslimat.Durum} durumundaki teslimat icin " +
                $"yola cikis yapilamaz (currentState={teslimat.Durum}).");
        }

        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> TeslimEtAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        int alinanBosAdet,
        string? teslimNotu,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        if (teslimat.Durum == TeslimatDurumu.TeslimEdildi)
        {
            // TeslimEt replay'i — tek mantiksal sonuc uretildi; ikinci
            // yazim no-op degil kararli replay sonucudur.
            return Ozetle(teslimat);
        }

        if (teslimat.Durum != TeslimatDurumu.Yolda)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {teslimat.Durum} durumundaki teslimat " +
                $"teslim edilemez (currentState={teslimat.Durum}).");
        }

        // Teslim kaniti + deneme Yolda->TeslimEdildi; deneme Yolda
        // degilse domain kararli DENEME_DURUM uretir.
        var deneme = teslimat.AktifDeneme()
            ?? throw new InvalidOperationException(
                $"DENEME_YOK: teslimat {teslimat.Id} icin acik deneme " +
                "bulunamadi — once yeni deneme acilmalidir.");
        deneme.TeslimEt(simdi, alinanBosAdet, teslimNotu);
        teslimat.DurumDegistir(TeslimatDurumu.TeslimEdildi, simdi);
        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> BasarisizBildirAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        string nedenKodu,
        string? notMetni,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        var deneme = teslimat.AktifDeneme();
        if (deneme is null)
        {
            // Aktif deneme yok: son kapanan deneme ayni neden koduyla
            // Basarisiz ise bu cagri tekrarlanmistir — kararli replay
            // sonucu dondurulur (sozlesme 4 turetilmis anahtar kurali).
            var sonBasarisiz = teslimat.Denemeler
                .Where(d => d.Durum == DenemeDurumu.Basarisiz)
                .OrderByDescending(d => d.Sira)
                .FirstOrDefault();
            if (sonBasarisiz?.NedenKodu == nedenKodu)
            {
                return Ozetle(teslimat);
            }

            throw new InvalidOperationException(
                $"DENEME_YOK: teslimat {teslimat.Id} icin acik deneme " +
                "bulunamadi.");
        }

        // Neden kumesi ve Yolda-durum kurali domaindedir — gecersiz
        // neden DENEME_NEDEN, Yolda disi deneme DENEME_DURUM ret verir.
        deneme.BasarisizBildir(nedenKodu, notMetni, simdi);
        await baglam.SaveChangesAsync(iptal);

        // TBP-185: olay ayni transaction'da yazilir. Replay yukarida
        // dondugu icin deneme basina tek olay olusur.
        var messageId = Guid.CreateVersion7();
        var correlationId = Activity.Current?.TraceId.ToString() ?? messageId.ToString();
        var causationId = $"deneme:{deneme.Id}";
        await baglam.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO tup.teslimat_olay (message_id, isletme_id, olay_adi,
                schema_revision, correlation_id, causation_id, kaynak_id,
                kaynak_version, olustugu_zaman)
            VALUES ({messageId}, {isletmeId}, 'DeliveryAttemptFailed', 1,
                {correlationId}, {causationId}, {teslimat.Id}, {deneme.Sira}, {simdi})
            """,
            iptal);
        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> DenemeTekrarlaAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        // Sozlesme 2.3: retry yalniz teslimat Yolda'dayken gecerlidir;
        // terminal teslimatta ve yol oncesinde deneme tekrarlama yok.
        if (teslimat.Durum != TeslimatDurumu.Yolda)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {teslimat.Durum} durumundaki teslimatta " +
                $"yeni deneme acilamaz (currentState={teslimat.Durum}).");
        }

        // DenemeAc domainde aktif-deneme ve terminal guard'i da zorlar.
        teslimat.DenemeAc(simdi);
        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    public async Task<TeslimatOzet> TeslimatiKapatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        if (teslimat.Durum == TeslimatDurumu.Basarisiz)
        {
            // Kapama replay'i — tek mantiksal sonuc uretildi; ikinci
            // yazim no-op degil kararli replay sonucudur.
            return Ozetle(teslimat);
        }

        if (teslimat.AktifDeneme() is not null)
        {
            throw new InvalidOperationException(
                $"DENEME_AKTIF: teslimat {teslimat.Id} uzerinde acik deneme " +
                "var — kapama once denemeyi terminal yapar " +
                "(BasarisizBildir veya iptal).");
        }

        teslimat.DurumDegistir(TeslimatDurumu.Basarisiz, simdi);
        await baglam.SaveChangesAsync(iptal);
        return Ozetle(teslimat);
    }

    public async Task DenemeIptalEtAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .Include(t => t.Denemeler)
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        // Iptal agaci "varsa" semantigi — teslimat veya aktif deneme
        // yoksa yapilacak is yoktur.
        if (teslimat?.AktifDeneme() is not { } deneme)
        {
            return;
        }

        deneme.IptalEt(simdi);
        await baglam.SaveChangesAsync(iptal);
    }

    public async Task IadeKapatAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        // Yukle oncesi terminal yapilmis gorevde teslimat henuz yok —
        // iade kapanisi "varsa" semantigi tasir.
        if (teslimat is null)
        {
            return;
        }

        teslimat.IadeyiKapat(simdi);
        await baglam.SaveChangesAsync(iptal);
    }

    public async Task<TeslimatOzet> TeslimatGetirByGorevAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gorevId,
        CancellationToken iptal = default)
    {
        await using var baglam = BaglamKurAsync(baglanti, islem);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var teslimat = await baglam.Teslimatlar
            .AsNoTracking()
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.GorevId == gorevId, iptal);
        if (teslimat is null)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_YOK: gorev icin teslimat bulunamadi ({gorevId}).");
        }

        return Ozetle(teslimat);
    }

    private DeliveryTenantVeritabaniBaglami BaglamKurAsync(
        DbConnection baglanti, DbTransaction islem)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        var secenekler = new DbContextOptionsBuilder<DeliveryTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new DeliveryTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }

    private static TeslimatOzet Ozetle(Teslimat teslimat) =>
        new(teslimat.Id, teslimat.IsletmeId, teslimat.SiparisId,
            teslimat.GorevId, teslimat.Durum.ToString());

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisit) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains(kisit) == true || pg.Message.Contains(kisit));
}
