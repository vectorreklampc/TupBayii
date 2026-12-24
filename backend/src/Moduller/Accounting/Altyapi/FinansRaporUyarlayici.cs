using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-183: IFinansRaporSozlesmesi implementasyonu. Kasa tutarlari ve
// cari bakiye projection'dan okunur; yalniz vade kirilimi, projection'da
// tutulmadigi icin cari_hareket'ten hesaplanir.
public sealed class FinansRaporUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IFinansRaporSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<KasaGunlukRaporSonucu> KasaGunlukListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly baslangic,
        DateOnly bitis,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamKur(baglanti);

        // Satirlar ile damga tek snapshot'tan okunur; araya giren kayit
        // yanitin icermedigi bir surumu damgalamasin.
        await using var islem = await baglam.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, iptal);

        var satirlar = await (
            from rapor in baglam.RaporKasaGunler.AsNoTracking()
            join kasa in baglam.Kasalar.AsNoTracking()
                on new { rapor.IsletmeId, Id = rapor.KasaId } equals new { kasa.IsletmeId, kasa.Id }
            where rapor.IsletmeId == isletmeId &&
                  rapor.IsGunu >= baslangic &&
                  rapor.IsGunu <= bitis
            orderby rapor.IsGunu, kasa.Ad, rapor.KasaId
            select new KasaGunlukRaporSatiri(
                rapor.KasaId,
                kasa.Ad,
                rapor.IsGunu,
                rapor.NakitGiris,
                rapor.NakitCikis,
                rapor.KartToplam,
                rapor.BankaToplam,
                rapor.SayimFarki,
                rapor.SatirSayisi,
                rapor.GunDurum,
                rapor.SayilanTutar,
                rapor.BeklenenTutar,
                rapor.Fark))
            .ToListAsync(iptal);

        // kaynakVersiyon araliktan bagimsiz son beslenme zamanidir —
        // istemci eskimeyi gorebilsin diye.
        var kaynakVersiyon = await baglam.RaporKasaGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId)
            .MaxAsync(rapor => (DateTimeOffset?)rapor.GuncellemeZamani, iptal);

        return new KasaGunlukRaporSonucu(satirlar, kaynakVersiyon);
    }

    public async Task<CariBakiyeRaporSonucu> CariBakiyeListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        DateOnly hesapGunu,
        int sayfa,
        int sayfaBoyutu,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentOutOfRangeException.ThrowIfLessThan(sayfa, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(sayfaBoyutu, 1);
        await using var baglam = BaglamKur(baglanti);

        // Bakiye projection'dan, vade kirilimi defterden okunur; araya
        // giren kayit ikisini ayristirmasin diye tek snapshot kullanilir.
        await using var islem = await baglam.Database.BeginTransactionAsync(
            IsolationLevel.RepeatableRead, iptal);

        var sorgu = baglam.RaporCariBakiyeler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId);
        var toplamSatir = await sorgu.CountAsync(iptal);
        var kaynakVersiyon = await sorgu
            .MaxAsync(rapor => (DateTimeOffset?)rapor.SonKayitZamani, iptal);
        var bakiyeler = await sorgu
            .OrderByDescending(rapor => rapor.BorcToplam - rapor.AlacakToplam)
            .ThenBy(rapor => rapor.MusteriId)
            .Skip((sayfa - 1) * sayfaBoyutu)
            .Take(sayfaBoyutu)
            .ToListAsync(iptal);

        var acikBorclar = await AcikBorclarAsync(
            baglam, isletmeId, [.. bakiyeler.Select(bakiye => bakiye.MusteriId)], iptal);

        var satirlar = bakiyeler
            .Select(bakiye => new CariBakiyeRaporSatiri(
                bakiye.MusteriId,
                bakiye.BorcToplam,
                bakiye.AlacakToplam,
                bakiye.NetBakiye,
                KirilimKur(acikBorclar[bakiye.MusteriId], hesapGunu)))
            .ToList();
        return new CariBakiyeRaporSonucu(satirlar, toplamSatir, kaynakVersiyon);
    }

    // Terslenen kayit ile tersi birlikte dislanir: ters kayit belirli
    // bir borcu geri alir, en eski borcu kapatmaz. Belge kimligi satis
    // ve teslimat posting'lerinin deterministik anahtarindan gelir;
    // kendi borcunu asan (ya da borcu terslenmis) odeme genel havuzda
    // kalir, boylece acik toplam her durumda max(0, net) olur.
    private static async Task<ILookup<Guid, AcikBorcSatiri>> AcikBorclarAsync(
        AccountingTenantVeritabaniBaglami baglam,
        Guid isletmeId,
        Guid[] musteriIdleri,
        CancellationToken iptal)
    {
        var satirlar = await baglam.Database
            .SqlQuery<AcikBorcSatiri>($"""
                WITH etkin AS (
                    SELECT h.id, h.musteri_id, h.turu, h.tutar, h.vade_tarihi, h.kayit_zamani,
                           CASE
                               WHEN h.turu = 'Borc'
                                    AND h.idempotency_key ~ '^(satis-cari|tahsilat):[^:]+:borc$'
                                 OR h.turu = 'Alacak'
                                    AND h.idempotency_key ~ '^(satis-cari:[^:]+:tahsilat|tahsilat:[^:]+):[0-9]+$'
                               THEN split_part(h.idempotency_key, ':', 1) || ':' ||
                                    split_part(h.idempotency_key, ':', 2)
                           END AS belge
                    FROM tup.cari_hareket h
                    WHERE h.isletme_id = {isletmeId}
                      AND h.musteri_id = ANY({musteriIdleri})
                      AND h.ters_kayit_id IS NULL
                      AND NOT EXISTS (
                          SELECT 1 FROM tup.cari_hareket t
                          WHERE t.isletme_id = h.isletme_id AND t.ters_kayit_id = h.id)
                ),
                belge_odeme AS (
                    SELECT musteri_id, belge, sum(tutar) AS tutar
                    FROM etkin
                    WHERE turu = 'Alacak' AND belge IS NOT NULL
                    GROUP BY musteri_id, belge
                ),
                borc AS (
                    SELECT e.id, e.musteri_id, e.vade_tarihi, e.kayit_zamani, e.tutar,
                           GREATEST(e.tutar - COALESCE(o.tutar, 0), 0) AS kalan
                    FROM etkin e
                    LEFT JOIN belge_odeme o ON o.musteri_id = e.musteri_id AND o.belge = e.belge
                    WHERE e.turu = 'Borc'
                ),
                havuz AS (
                    SELECT a.musteri_id,
                           a.tutar - COALESCE(k.tutar, 0) AS tutar
                    FROM (SELECT musteri_id, sum(tutar) AS tutar
                          FROM etkin WHERE turu = 'Alacak' GROUP BY musteri_id) a
                    LEFT JOIN (SELECT musteri_id, sum(tutar - kalan) AS tutar
                               FROM borc GROUP BY musteri_id) k ON k.musteri_id = a.musteri_id
                ),
                sirali AS (
                    SELECT b.musteri_id, b.vade_tarihi, b.kalan,
                           sum(b.kalan) OVER (
                               PARTITION BY b.musteri_id
                               ORDER BY COALESCE(b.vade_tarihi, (b.kayit_zamani AT TIME ZONE 'UTC')::date),
                                        b.kayit_zamani, b.id) AS birikimli
                    FROM borc b
                )
                SELECT s.musteri_id AS "MusteriId",
                       s.vade_tarihi AS "VadeTarihi",
                       sum(LEAST(s.kalan, GREATEST(s.birikimli - COALESCE(p.tutar, 0), 0))) AS "Tutar"
                FROM sirali s
                LEFT JOIN havuz p ON p.musteri_id = s.musteri_id
                GROUP BY s.musteri_id, s.vade_tarihi
                """)
            .ToListAsync(iptal);
        return satirlar.ToLookup(satir => satir.MusteriId);
    }

    private static CariAcikBorcKirilimi KirilimKur(
        IEnumerable<AcikBorcSatiri> acikBorclar, DateOnly hesapGunu)
    {
        var vadesiz = 0m;
        var dilimler = new decimal[Enum.GetValues<VadeAsimDilimi>().Length];
        foreach (var borc in acikBorclar)
        {
            if (borc.VadeTarihi is { } vade)
            {
                dilimler[(int)VadeAsimi.Dilim(vade, hesapGunu)] += borc.Tutar;
            }
            else
            {
                vadesiz += borc.Tutar;
            }
        }

        return new CariAcikBorcKirilimi(
            vadesiz,
            dilimler[(int)VadeAsimDilimi.VadesiGelmemis],
            dilimler[(int)VadeAsimDilimi.Gecikme1Ve30],
            dilimler[(int)VadeAsimDilimi.Gecikme31Ve60],
            dilimler[(int)VadeAsimDilimi.Gecikme61Ve90],
            dilimler[(int)VadeAsimDilimi.Gecikme90Uzeri]);
    }

    private sealed record AcikBorcSatiri(Guid MusteriId, DateOnly? VadeTarihi, decimal Tutar);

    private AccountingTenantVeritabaniBaglami BaglamKur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }
}
