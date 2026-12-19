using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-136 / Siparis-Teslimat-Filo sozlesmesi 2.4 adim 4:
// ITeslimatTahsilatSozlesmesi implementasyonu. Baglam cagiranin
// baglantisi uzerine kurulur ve verilen transaction'a enlist edilir —
// posting cagiranin tek commit sinirina katilir. Posting'ler musteri
// bazinda advisory lock ile serilestirilir; kilit namespace'i satis
// posting'ininkiyle aynidir (20261214) — teslimat ve satis
// posting'leri ayni musteri uzerinde birbirine karsi serilestirilir
// (INV-FIN-003).
public sealed class TeslimatTahsilatSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : ITeslimatTahsilatSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<Guid> TeslimatTahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid teslimatId,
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

        if (teslimatId == Guid.Empty)
        {
            throw new ArgumentException("Teslimat kimligi bos olamaz.", nameof(teslimatId));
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

        // Satis posting'iyle ayni kilit namespace'i — ayni musterinin
        // cari degerlendirmesi tum posting yollarinda serilestirilir.
        await baglam.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({musteriId.ToString()}))",
            iptal);

        var netCariEtki = genelToplam - tahsilatToplami;
        var sart = await baglam.MusteriKrediSartlari
            .SingleOrDefaultAsync(s => s.MusteriId == musteriId, iptal);

        // Net cari etki limiti asiyorsa ve isletme politikasi yonetici
        // onayi zorluyorsa posting reddedilir — teslim tx'i tamamen
        // geri alinir (kismi teslim + kismi cari kalmaz).
        if (netCariEtki > 0 && sart?.KrediLimiti is not null)
        {
            var acikBakiye = await baglam.CariHareketler
                .Where(h => h.MusteriId == musteriId)
                .SumAsync(h => h.Turu == CariHareketTuru.Borc ? h.Tutar : -h.Tutar, iptal);
            if (sart.KrediDurumunuDegerlendir(acikBakiye + netCariEtki) == KrediDurumu.LimitAsiminda &&
                krediLimitAsimiReddedilir)
            {
                throw new InvalidOperationException(
                    "KREDI_LIMIT_ASIMI: teslimat musterinin kredi limitini asiyor; " +
                    "yonetici onayi gerekli.");
            }
        }

        // Brut borc + tahsilat ayrimi (INV-FIN-001): genel toplam Borc,
        // her tahsilat satiri ayri Alacak. Anahtar kalibi sozlesme 2.4
        // 'tahsilat:{deliveryId}' turetilmis anahtaridir.
        var borc = CariHareket.Olustur(
            isletmeId, musteriId, CariHareketTuru.Borc, genelToplam, belgeNo,
            "Teslimat brut borc", $"tahsilat:{teslimatId}:borc", simdi,
            sart?.VadeTarihiHesapla(simdi));
        baglam.CariHareketler.Add(borc);

        foreach (var satiri in tahsilatlar)
        {
            baglam.CariHareketler.Add(
                CariHareket.Olustur(
                    isletmeId, musteriId, CariHareketTuru.Alacak, satiri.Tutar, belgeNo,
                    "Teslimat tahsilat", $"tahsilat:{teslimatId}:{satiri.Sira}",
                    simdi));
        }

        await baglam.SaveChangesAsync(iptal);
        return borc.Id;
    }
}
