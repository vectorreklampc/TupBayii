using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Sales.Domain;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// TBP-181 / SOT-REP-001 (sozlesme 4): rapor_satis_gun projection'i ile
// satis ledger'i ayni beklenen satir kumesi uzerinden karsilastirilir;
// fark append-only rapor_satis_uyum'a gorunur kayitla yazilir — sessiz
// duzeltme yok; onarim yalniz rapor_satis_gun_rebuild iledir.
public sealed class SatisRaporUyumlastirici(SalesTenantVeritabaniBaglami baglam)
{
    public sealed record UyumKalemi(
        string Kaynak, string Anahtar, string Alan, string DefterDegeri, string ProjectionDegeri);

    public sealed record UyumSonucu(
        Guid UyumId, bool DriftVar, IReadOnlyList<UyumKalemi> Farklar, bool Onarildi);

    public async Task<UyumSonucu> UyumlaAsync(
        Guid isletmeId, bool onar, CancellationToken iptal = default)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(iptal);

        // Kaynak tablolari calisma boyunca dondur: satis gecis UPDATE'i
        // (ROW EXCLUSIVE) bu kilitle cakisir — rapor ile rebuild ayni
        // ledger'i gorur; eszamanli uyumlar serilesir.
        await baglam.Database.ExecuteSqlAsync(
            $"LOCK TABLE tup.satis, tup.satis_odeme IN SHARE ROW EXCLUSIVE MODE",
            iptal);

        var farklar = await FarklariGetirAsync(isletmeId, iptal);

        var onarildi = onar && farklar.Count > 0;
        if (onarildi)
        {
            await baglam.Database.ExecuteSqlAsync(
                $"SELECT tup.rapor_satis_gun_rebuild({isletmeId})", iptal);
        }

        var uyum = RaporUyum.Olustur(
            isletmeId,
            RaporUyum.KaynakSatisGun,
            farklar.Count > 0,
            farklar.Count,
            onarildi,
            farklar.Count == 0 ? "drift yok" : DetayMetni(farklar),
            DateTimeOffset.UtcNow);
        baglam.RaporUyumlar.Add(uyum);
        await baglam.SaveChangesAsync(iptal);
        await islem.CommitAsync(iptal);

        return new UyumSonucu(uyum.Id, farklar.Count > 0, farklar, onarildi);
    }

    private async Task<List<UyumKalemi>> FarklariGetirAsync(
        Guid isletmeId, CancellationToken iptal)
    {
        var defter = await baglam.Database
            .SqlQuery<DefterSatiri>($"""
                SELECT gunleri.gun AS "IsGunu",
                       e.tamamlanan_adet::int AS "TamamlananAdet",
                       e.tamamlanan_tutar AS "TamamlananTutar",
                       e.nakit_tutar AS "NakitTutar",
                       e.kart_tutar AS "KartTutar",
                       e.banka_tutar AS "BankaTutar",
                       e.cari_tutar AS "CariTutar",
                       e.iptal_adet::int AS "IptalAdet",
                       e.iptal_tutar AS "IptalTutar",
                       e.ters_adet::int AS "TersAdet",
                       e.ters_tutar AS "TersTutar",
                       e.guncelleme_zamani AS "GuncellemeZamani"
                FROM (
                    SELECT DISTINCT gun FROM (
                        SELECT (s.tamamlanma_zamani AT TIME ZONE 'Europe/Istanbul')::date AS gun FROM tup.satis s
                        WHERE s.isletme_id = {isletmeId} AND s.tamamlanma_zamani IS NOT NULL
                        UNION ALL
                        SELECT (s.iptal_zamani AT TIME ZONE 'Europe/Istanbul')::date FROM tup.satis s
                        WHERE s.isletme_id = {isletmeId} AND s.iptal_zamani IS NOT NULL
                        UNION ALL
                        SELECT (s.ters_zamani AT TIME ZONE 'Europe/Istanbul')::date FROM tup.satis s
                        WHERE s.isletme_id = {isletmeId} AND s.ters_zamani IS NOT NULL) g) gunleri
                CROSS JOIN LATERAL (SELECT * FROM tup.rapor_satis_gun_beklenen(
                    {isletmeId}, gunleri.gun)) e
                WHERE e.guncelleme_zamani IS NOT NULL
                """)
            .ToListAsync(iptal);

        var projection = await baglam.RaporSatisGunler.AsNoTracking()
            .Where(rapor => rapor.IsletmeId == isletmeId)
            .ToListAsync(iptal);

        var defterHarita = defter.ToDictionary(satir => satir.IsGunu);
        var farklar = new List<UyumKalemi>();

        foreach (var satir in projection)
        {
            defterHarita.Remove(satir.IsGunu, out var beklenen);
            if (beklenen is null)
            {
                farklar.Add(new UyumKalemi(
                    RaporUyum.KaynakSatisGun, satir.IsGunu.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    "satir", "yok", "var"));
                continue;
            }

            Kiyasla(farklar, satir.IsGunu, "tamamlanan_adet", beklenen.TamamlananAdet, satir.TamamlananAdet);
            Kiyasla(farklar, satir.IsGunu, "tamamlanan_tutar", beklenen.TamamlananTutar, satir.TamamlananTutar);
            Kiyasla(farklar, satir.IsGunu, "nakit_tutar", beklenen.NakitTutar, satir.NakitTutar);
            Kiyasla(farklar, satir.IsGunu, "kart_tutar", beklenen.KartTutar, satir.KartTutar);
            Kiyasla(farklar, satir.IsGunu, "banka_tutar", beklenen.BankaTutar, satir.BankaTutar);
            Kiyasla(farklar, satir.IsGunu, "cari_tutar", beklenen.CariTutar, satir.CariTutar);
            Kiyasla(farklar, satir.IsGunu, "iptal_adet", beklenen.IptalAdet, satir.IptalAdet);
            Kiyasla(farklar, satir.IsGunu, "iptal_tutar", beklenen.IptalTutar, satir.IptalTutar);
            Kiyasla(farklar, satir.IsGunu, "ters_adet", beklenen.TersAdet, satir.TersAdet);
            Kiyasla(farklar, satir.IsGunu, "ters_tutar", beklenen.TersTutar, satir.TersTutar);
            Kiyasla(farklar, satir.IsGunu, "guncelleme_zamani",
                beklenen.GuncellemeZamani, satir.GuncellemeZamani);
        }

        // Kaynakta izi olup projection'da satiri olmayan gunler.
        foreach (var gun in defterHarita.Keys)
        {
            farklar.Add(new UyumKalemi(
                RaporUyum.KaynakSatisGun, gun.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                "satir", "var", "yok"));
        }

        return farklar;
    }

    private static void Kiyasla<T>(
        List<UyumKalemi> farklar, DateOnly gun, string alan, T beklenen, T gercek)
        where T : notnull
    {
        if (!EqualityComparer<T>.Default.Equals(beklenen, gercek))
        {
            farklar.Add(new UyumKalemi(
                RaporUyum.KaynakSatisGun,
                $"{gun:yyyy-MM-dd}",
                alan,
                Metinlestir(beklenen),
                Metinlestir(gercek)));
        }
    }

    private static string Metinlestir<T>(T deger) where T : notnull => deger switch
    {
        decimal sayi => sayi.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture),
        DateTimeOffset zaman => zaman.ToString("O"),
        _ => deger.ToString() ?? string.Empty,
    };

    private static string DetayMetni(IReadOnlyList<UyumKalemi> farklar)
    {
        var metin = string.Join("; ", farklar.Select(fark =>
            $"{fark.Anahtar} {fark.Alan}: defter={fark.DefterDegeri} projeksiyon={fark.ProjectionDegeri}"));
        return metin.Length > 4000 ? $"{metin[..3996]}..." : metin;
    }

    private sealed class DefterSatiri
    {
        public DateOnly IsGunu { get; set; }
        public int TamamlananAdet { get; set; }
        public decimal TamamlananTutar { get; set; }
        public decimal NakitTutar { get; set; }
        public decimal KartTutar { get; set; }
        public decimal BankaTutar { get; set; }
        public decimal CariTutar { get; set; }
        public int IptalAdet { get; set; }
        public decimal IptalTutar { get; set; }
        public int TersAdet { get; set; }
        public decimal TersTutar { get; set; }
        public DateTimeOffset GuncellemeZamani { get; set; }
    }
}
