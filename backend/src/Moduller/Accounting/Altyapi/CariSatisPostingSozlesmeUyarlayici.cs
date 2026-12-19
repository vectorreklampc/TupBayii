using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-120 / Satis-POS sozlesmesi 2.3-2.4: ICariSatisPostingSozlesmesi
// implementasyonu. Baglam cagiranin baglantisi uzerine kurulur ve
// verilen transaction'a enlist edilir — posting cagiranin tek commit
// sinirina katilir. Posting'ler musteri bazinda advisory lock ile
// serilestirilir: bakiye/limit degerlendirmesi ile kayit arasinda
// yarissiz kalir (INV-FIN-003; MusteriCariUclari kalibi korunur).
public sealed class CariSatisPostingSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ICariSatisPostingSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid> SatisPostingYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid satisId,
        string belgeNo,
        decimal genelToplam,
        IReadOnlyList<CariTahsilatSatiri> tahsilatlar,
        bool krediLimitAsimiReddedilir,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (satisId == Guid.Empty)
        {
            throw new ArgumentException("Satis kimligi bos olamaz.", nameof(satisId));
        }

        ArgumentNullException.ThrowIfNull(tahsilatlar);
        if (genelToplam <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(genelToplam), genelToplam, "Genel toplam pozitif olmalidir.");
        }

        var tahsilatToplami = tahsilatlar.Sum(satiri => satiri.Tutar);
        if (tahsilatlar.Any(satiri => satiri.Tutar <= 0) || tahsilatToplami > genelToplam)
        {
            throw new ArgumentException(
                "Tahsilat satirlari pozitif olmali ve toplami genel toplami asamaz.",
                nameof(tahsilatlar));
        }

        // Cagiranin baglantisini/transaction'ini kullanan tek-adimlik
        // baglam — disaridan verilen baglanti bu baglamca kapatilmaz.
        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        // Posting'ler musteri bazinda serilestirilir: idempotency
        // kontrolu ve bakiye/limit degerlendirmesi ile kayit arasindaki
        // yarisi kapatir (INV-FIN-003).
        await baglam.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({musteriId.ToString()}))",
            iptal);

        var netCariEtki = genelToplam - tahsilatToplami;
        var sart = await baglam.MusteriKrediSartlari
            .SingleOrDefaultAsync(s => s.MusteriId == musteriId, iptal);

        // Net cari etki limiti asiyorsa ve isletme politikasi yonetici
        // onayi zorluyorsa posting reddedilir; reddin kararliligi icin
        // sabit hata kodu tasir (Figma 8:211).
        if (netCariEtki > 0 && sart?.KrediLimiti is not null)
        {
            var acikBakiye = await baglam.CariHareketler
                .Where(h => h.MusteriId == musteriId)
                .SumAsync(h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar, iptal);
            if (sart.KrediDurumunuDegerlendir(acikBakiye + netCariEtki) == KrediDurumu.LimitAsiminda &&
                krediLimitAsimiReddedilir)
            {
                throw new InvalidOperationException(
                    "KREDI_LIMIT_ASIMI: satis musterinin kredi limitini asiyor; " +
                    "yonetici onayi gerekli.");
            }
        }

        // Brut borc + tahsilat ayrimi (sozlesme 2.4 / INV-FIN-001):
        // genel toplam Borc, her tahsilat satiri ayri Alacak; Cari
        // satiri tahsilat listesine girmediginden ayri kayit uretmez.
        var borc = CariHareket.Olustur(
            isletmeId, musteriId, CariHareketTuru.Borc, genelToplam, belgeNo,
            "Satis brut borc", $"satis-cari:{satisId}:borc", simdi,
            sart?.VadeTarihiHesapla(simdi));
        baglam.CariHareketler.Add(borc);

        foreach (var satiri in tahsilatlar)
        {
            baglam.CariHareketler.Add(
                CariHareket.Olustur(
                    isletmeId, musteriId, CariHareketTuru.Alacak, satiri.Tutar, belgeNo,
                    "Satis tahsilat", $"satis-cari:{satisId}:tahsilat:{satiri.Sira}",
                    simdi));
        }

        await baglam.SaveChangesAsync(iptal);
        return borc.Id;
    }

    public async Task<IReadOnlyList<Guid>> SatisTersPostingYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid satisId,
        DateTimeOffset simdi,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }

        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (satisId == Guid.Empty)
        {
            throw new ArgumentException("Satis kimligi bos olamaz.", nameof(satisId));
        }

        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        await using var baglam = new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        // Satis posting'leriyle ayni musteri kilit namespace'i — ters
        // yazim ile olasi es zamanli posting serilestirilir.
        await baglam.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({musteriId.ToString()}))",
            iptal);

        var orijinaller = await baglam.CariHareketler
            .Where(hareket =>
                hareket.IsletmeId == isletmeId &&
                hareket.MusteriId == musteriId &&
                hareket.IdempotencyAnahtari.StartsWith($"satis-cari:{satisId}:"))
            .OrderBy(hareket => hareket.IdempotencyAnahtari)
            .ToListAsync(iptal);
        if (orijinaller.All(hareket => hareket.Turu != CariHareketTuru.Borc))
        {
            throw new InvalidOperationException(
                $"CARI_TERS: satis {satisId} icin orijinal borc kaydi bulunamadi; " +
                "posting'siz musterili satis terslenemez.");
        }

        // 'satis-cari:{id}:borc' -> 'satis-ters:{id}:borc';
        // ':tahsilat:{sira}' suffix'i aynen tasinir — deterministik
        // anahtar tekrar cagrinin ikinci etki uretmesini engeller.
        var tersler = orijinaller
            .Select(orijinal => CariHareket.TersKayitOlustur(
                orijinal,
                $"satis-ters:{satisId}:" +
                    orijinal.IdempotencyAnahtari[($"satis-cari:{satisId}:".Length)..],
                simdi))
            .ToList();
        baglam.CariHareketler.AddRange(tersler);
        await baglam.SaveChangesAsync(iptal);
        return tersler.Select(ters => ters.Id).ToList();
    }
}
