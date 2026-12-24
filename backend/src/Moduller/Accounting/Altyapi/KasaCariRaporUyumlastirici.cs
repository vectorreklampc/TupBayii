using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Accounting.Domain;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-149 / SOT-ACC-002: kasa-gun ve cari bakiye projection'larinin
// drift tespit ve onarim sahipligi (StokBakiyeUyumlastirici kalibi).
// Ledger'dan bagimsiz hesaplanan degerler projection'la
// karsilastirilir; her calisma rapor_uyum'a gorunur kayit birakir.
// Duzeltme yalnizca rebuild fonksiyonlariyla yapilir — rebuild
// deterministik olarak ayni ledger'dan ayni projection'i uretir.
// Hesap, onarim ve uyum kaydi tek transaction sinirindadir.
public sealed class KasaCariRaporUyumlastirici(AccountingTenantVeritabaniBaglami baglam)
{
    public sealed record UyumKalemi(
        string Kaynak, string Anahtar, string Alan, string DefterDegeri, string ProjectionDegeri);

    public sealed record UyumSonucu(
        Guid UyumId, bool DriftVar, IReadOnlyList<UyumKalemi> Farklar, bool Onarildi);

    public async Task<UyumSonucu> UyumlaAsync(
        Guid isletmeId, string kaynak, bool onar, CancellationToken cancellationToken = default)
    {
        if (kaynak is not (RaporUyum.KaynakKasaGun or RaporUyum.KaynakCariBakiye))
        {
            throw new ArgumentException(
                "Uyum kaynagi tanimli kumeden olmalidir.", nameof(kaynak));
        }

        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);

        // Kaynak tablolari calisma boyunca dondur: hareket INSERT'i
        // (ROW EXCLUSIVE) bu kilitle cakisir — rapor ile rebuild ayni
        // ledger'i gorur; eszamanli uyumlar serilesir.
        if (kaynak == RaporUyum.KaynakKasaGun)
        {
            await baglam.Database.ExecuteSqlAsync(
                $"LOCK TABLE tup.kasa_hareket, tup.gun_sonu IN SHARE ROW EXCLUSIVE MODE",
                cancellationToken);
        }
        else
        {
            await baglam.Database.ExecuteSqlAsync(
                $"LOCK TABLE tup.cari_hareket IN SHARE ROW EXCLUSIVE MODE",
                cancellationToken);
        }

        var farklar = kaynak == RaporUyum.KaynakKasaGun
            ? await KasaGunFarklariAsync(isletmeId, cancellationToken)
            : await CariBakiyeFarklariAsync(isletmeId, cancellationToken);

        var onarildi = onar && farklar.Count > 0;
        if (onarildi)
        {
            if (kaynak == RaporUyum.KaynakKasaGun)
            {
                await baglam.Database.ExecuteSqlAsync(
                    $"SELECT tup.rapor_kasa_gun_rebuild({isletmeId})", cancellationToken);
            }
            else
            {
                await baglam.Database.ExecuteSqlAsync(
                    $"SELECT tup.rapor_cari_bakiye_rebuild({isletmeId})", cancellationToken);
            }
        }

        var uyum = RaporUyum.Olustur(
            isletmeId,
            kaynak,
            farklar.Count > 0,
            farklar.Count,
            onarildi,
            farklar.Count == 0 ? "drift yok" : DetayMetni(farklar),
            DateTimeOffset.UtcNow);
        baglam.RaporUyumlar.Add(uyum);
        await baglam.SaveChangesAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return new UyumSonucu(uyum.Id, farklar.Count > 0, farklar, onarildi);
    }

    // gun_sonu kaydi olup hareketsiz gunler dahil iki kaynak union
    // uzerinden beklenen satir kumesi; projection'la birebir
    // karsilastirilir.
    private async Task<List<UyumKalemi>> KasaGunFarklariAsync(
        Guid isletmeId, CancellationToken cancellationToken)
    {
        var defter = await baglam.Database
            .SqlQuery<KasaGunDefterSatiri>($"""
                SELECT COALESCE(k.kasa_id, g.kasa_id) AS "KasaId",
                       COALESCE(k.is_gunu, g.is_gunu) AS "IsGunu",
                       COALESCE(k.nakit_giris, 0) AS "NakitGiris",
                       COALESCE(k.nakit_cikis, 0) AS "NakitCikis",
                       COALESCE(k.kart_toplam, 0) AS "KartToplam",
                       COALESCE(k.banka_toplam, 0) AS "BankaToplam",
                       COALESCE(k.sayim_farki, 0) AS "SayimFarki",
                       COALESCE(k.satir_sayisi, 0) AS "SatirSayisi",
                       g.durum AS "GunDurum", g.sayilan_tutar AS "SayilanTutar",
                       g.beklenen_tutar AS "BeklenenTutar", g.fark AS "Fark",
                       GREATEST(k.son_zaman, GREATEST(g.olusturma_zamani,
                           COALESCE(g.fark_onay_zamani, g.olusturma_zamani))) AS "GuncellemeZamani"
                FROM (
                    SELECT h.isletme_id, h.kasa_id, h.is_gunu,
                           COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Giris'
                               AND h.turu <> 'SayimFarki'
                               AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_giris,
                           COALESCE(sum(h.tutar) FILTER (WHERE h.yon = 'Cikis'
                               AND h.turu <> 'SayimFarki'
                               AND (h.odeme_turu IS NULL OR h.odeme_turu = 'Nakit')), 0) AS nakit_cikis,
                           COALESCE(sum(CASE WHEN h.yon = 'Giris' THEN h.tutar ELSE -h.tutar END)
                               FILTER (WHERE h.odeme_turu = 'Kart'), 0) AS kart_toplam,
                           COALESCE(sum(CASE WHEN h.yon = 'Giris' THEN h.tutar ELSE -h.tutar END)
                               FILTER (WHERE h.odeme_turu = 'Banka'), 0) AS banka_toplam,
                           COALESCE(sum(CASE WHEN h.yon = 'Giris' THEN h.tutar ELSE -h.tutar END)
                               FILTER (WHERE h.turu = 'SayimFarki'), 0) AS sayim_farki,
                           count(*)::int AS satir_sayisi,
                           max(h.kayit_zamani) AS son_zaman
                    FROM tup.kasa_hareket h
                    WHERE h.isletme_id = {isletmeId}
                    GROUP BY h.isletme_id, h.kasa_id, h.is_gunu) k
                FULL OUTER JOIN tup.gun_sonu g ON g.isletme_id = k.isletme_id
                    AND g.kasa_id = k.kasa_id
                    AND g.is_gunu = k.is_gunu
                WHERE COALESCE(k.isletme_id, g.isletme_id) = {isletmeId}
                """)
            .ToListAsync(cancellationToken);

        var projection = await baglam.RaporKasaGunler.AsNoTracking()
            .Where(r => r.IsletmeId == isletmeId)
            .ToListAsync(cancellationToken);

        var defterHarita = defter
            .Where(d => d.KasaId != Guid.Empty)
            .ToDictionary(d => (d.KasaId, d.IsGunu));
        var farklar = new List<UyumKalemi>();

        foreach (var satir in projection)
        {
            var anahtar = (satir.KasaId, satir.IsGunu);
            defterHarita.Remove(anahtar, out var beklenen);
            if (beklenen is null)
            {
                farklar.Add(new UyumKalemi(
                    RaporUyum.KaynakKasaGun, $"{satir.KasaId}:{satir.IsGunu:yyyy-MM-dd}",
                    "satir", "yok", "var"));
                continue;
            }

            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "nakit_giris", beklenen.NakitGiris, satir.NakitGiris);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "nakit_cikis", beklenen.NakitCikis, satir.NakitCikis);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "kart_toplam", beklenen.KartToplam, satir.KartToplam);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "banka_toplam", beklenen.BankaToplam, satir.BankaToplam);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "sayim_farki", beklenen.SayimFarki, satir.SayimFarki);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "satir_sayisi",
                beklenen.SatirSayisi, satir.SatirSayisi);

            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "gun_durum", beklenen.GunDurum, satir.GunDurum);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "sayilan_tutar", beklenen.SayilanTutar, satir.SayilanTutar);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "beklenen_tutar", beklenen.BeklenenTutar, satir.BeklenenTutar);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "fark", beklenen.Fark, satir.Fark);
            Kiyasla(farklar, satir.KasaId, satir.IsGunu, "guncelleme_zamani",
                beklenen.GuncellemeZamani, satir.GuncellemeZamani);
        }

        // Kaynaklarda izi olup projection'da satiri olmayan gunler.
        foreach (var (anahtar, _) in defterHarita)
        {
            farklar.Add(new UyumKalemi(
                RaporUyum.KaynakKasaGun, $"{anahtar.KasaId}:{anahtar.IsGunu:yyyy-MM-dd}",
                "satir", "var", "yok"));
        }

        return farklar;
    }

    private async Task<List<UyumKalemi>> CariBakiyeFarklariAsync(
        Guid isletmeId, CancellationToken cancellationToken)
    {
        var defter = await baglam.Database
            .SqlQuery<CariDefterSatiri>($"""
                SELECT h.musteri_id AS "MusteriId",
                       COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Borc'), 0) AS "BorcToplam",
                       COALESCE(sum(h.tutar) FILTER (WHERE h.turu = 'Alacak'), 0) AS "AlacakToplam",
                       count(*)::int AS "SatirSayisi",
                       max(h.kayit_zamani) AS "SonKayitZamani"
                FROM tup.cari_hareket h
                WHERE h.isletme_id = {isletmeId}
                GROUP BY h.musteri_id
                """)
            .ToListAsync(cancellationToken);

        var projection = await baglam.RaporCariBakiyeler.AsNoTracking()
            .Where(r => r.IsletmeId == isletmeId)
            .ToListAsync(cancellationToken);

        var defterHarita = defter.ToDictionary(d => d.MusteriId);
        var farklar = new List<UyumKalemi>();

        foreach (var satir in projection)
        {
            defterHarita.Remove(satir.MusteriId, out var beklenen);
            if (beklenen is null)
            {
                farklar.Add(new UyumKalemi(
                    RaporUyum.KaynakCariBakiye, satir.MusteriId.ToString(),
                    "satir", "yok", "var"));
                continue;
            }

            if (beklenen.BorcToplam != satir.BorcToplam ||
                beklenen.AlacakToplam != satir.AlacakToplam ||
                beklenen.SatirSayisi != satir.SatirSayisi ||
                beklenen.SonKayitZamani != satir.SonKayitZamani)
            {
                farklar.Add(new UyumKalemi(
                    RaporUyum.KaynakCariBakiye, satir.MusteriId.ToString(),
                    "bakiye",
                    $"{beklenen.BorcToplam}/{beklenen.AlacakToplam}/{beklenen.SatirSayisi}/{beklenen.SonKayitZamani:O}",
                    $"{satir.BorcToplam}/{satir.AlacakToplam}/{satir.SatirSayisi}/{satir.SonKayitZamani:O}"));
            }
        }

        foreach (var musteriId in defterHarita.Keys)
        {
            farklar.Add(new UyumKalemi(
                RaporUyum.KaynakCariBakiye, musteriId.ToString(), "satir", "var", "yok"));
        }

        return farklar;
    }

    private static void Kiyasla(
        List<UyumKalemi> farklar, Guid kasaId, DateOnly isGunu, string alan,
        object? beklenen, object? projection)
    {
        if (!Equals(beklenen, projection))
        {
            farklar.Add(new UyumKalemi(
                RaporUyum.KaynakKasaGun, $"{kasaId}:{isGunu:yyyy-MM-dd}", alan,
                Convert.ToString(beklenen, CultureInfo.InvariantCulture) ?? "NULL",
                Convert.ToString(projection, CultureInfo.InvariantCulture) ?? "NULL"));
        }
    }

    private static string DetayMetni(List<UyumKalemi> farklar)
    {
        var parcalar = farklar.Select(f =>
            $"{f.Kaynak}:{f.Anahtar}:{f.Alan} {f.ProjectionDegeri}->{f.DefterDegeri}").ToList();
        var detay = string.Join("; ", parcalar);
        if (detay.Length <= 4000)
        {
            return detay;
        }

        var eklenen = 0;
        var uzunluk = 0;
        foreach (var parca in parcalar)
        {
            uzunluk += parca.Length + (eklenen > 0 ? 2 : 0);
            if (uzunluk > 3900)
            {
                return string.Join("; ", parcalar.Take(eklenen)) +
                    $" +{parcalar.Count - eklenen} fark daha";
            }

            eklenen++;
        }

        return detay;
    }

    private sealed class KasaGunDefterSatiri
    {
        public Guid KasaId { get; set; }

        public DateOnly IsGunu { get; set; }

        public decimal NakitGiris { get; set; }

        public decimal NakitCikis { get; set; }

        public decimal KartToplam { get; set; }

        public decimal BankaToplam { get; set; }

        public decimal SayimFarki { get; set; }

        public int SatirSayisi { get; set; }

        public string? GunDurum { get; set; }

        public decimal? SayilanTutar { get; set; }

        public decimal? BeklenenTutar { get; set; }

        public decimal? Fark { get; set; }

        public DateTimeOffset? GuncellemeZamani { get; set; }
    }

    private sealed class CariDefterSatiri
    {
        public Guid MusteriId { get; set; }

        public decimal BorcToplam { get; set; }

        public decimal AlacakToplam { get; set; }

        public int SatirSayisi { get; set; }

        public DateTimeOffset SonKayitZamani { get; set; }
    }
}
