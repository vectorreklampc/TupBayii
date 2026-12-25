using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Delivery.Domain;

namespace TupBayiProje.Moduller.Delivery.Altyapi;

// TBP-184 / SOT-REP-001 (sozlesme 3.3): rapor_teslimat_gun, teslimat ve
// deneme kayitlarindan yeniden hesaplanan beklenen satirlarla
// karsilastirilir. Fark append-only rapor_teslimat_uyum'a gorunur
// kayitla yazilir; onarim yalniz rapor_teslimat_gun_rebuild iledir.
public sealed class TeslimatRaporUyumlastirici(DeliveryTenantVeritabaniBaglami baglam)
{
    private static readonly (string Alan, Func<RaporTeslimatGun, object> Deger)[] Alanlar =
    [
        ("teslim_edilen_adet", satir => satir.TeslimEdilenAdet),
        ("basarisiz_adet", satir => satir.BasarisizAdet),
        ("alinan_bos_toplam", satir => satir.AlinanBosToplam),
        ("musteri_yok_adet", satir => satir.MusteriYokAdet),
        ("adres_hatali_adet", satir => satir.AdresHataliAdet),
        ("odeme_reddi_adet", satir => satir.OdemeReddiAdet),
        ("diger_adet", satir => satir.DigerAdet),
        ("guncelleme_zamani", satir => satir.GuncellemeZamani),
    ];

    public sealed record UyumKalemi(
        string Anahtar, string Alan, string KayitDegeri, string ProjectionDegeri);

    public sealed record UyumSonucu(
        Guid UyumId, bool DriftVar, IReadOnlyList<UyumKalemi> Farklar, bool Onarildi);

    public async Task<UyumSonucu> UyumlaAsync(
        Guid isletmeId, bool onar, CancellationToken iptal = default)
    {
        await using var islem = await baglam.Database.BeginTransactionAsync(iptal);

        // Kaynak tablolar yerine projection kilitlenir: her kapanis ayni
        // tx'te projection'a da yazdigi icin bu tek kilit yeterlidir ve
        // iki kaynak tablonun kilit sirasi sorununu (deadlock) dogurmaz.
        await baglam.Database.ExecuteSqlAsync(
            $"LOCK TABLE tup.rapor_teslimat_gun IN SHARE ROW EXCLUSIVE MODE", iptal);

        var farklar = await FarklariGetirAsync(isletmeId, iptal);
        var onarildi = onar && farklar.Count > 0;
        if (onarildi)
        {
            await baglam.Database.ExecuteSqlAsync(
                $"SELECT tup.rapor_teslimat_gun_rebuild({isletmeId})", iptal);
        }

        var uyum = RaporUyum.Olustur(
            isletmeId,
            farklar.Count,
            onarildi,
            farklar.Count == 0 ? "drift yok" : DetayMetni(farklar),
            DateTimeOffset.UtcNow);
        baglam.RaporUyumlar.Add(uyum);
        await baglam.SaveChangesAsync(iptal);
        await islem.CommitAsync(iptal);

        return new UyumSonucu(uyum.Id, uyum.DriftVar, farklar, onarildi);
    }

    private async Task<List<UyumKalemi>> FarklariGetirAsync(Guid isletmeId, CancellationToken iptal)
    {
        var beklenenler = await baglam.RaporTeslimatGunler
            .FromSql($"""
                SELECT {isletmeId} AS isletme_id, e.*
                FROM tup.rapor_teslimat_gun_beklenen({isletmeId}, '-infinity', 'infinity') e
                """)
            .AsNoTracking()
            .ToDictionaryAsync(satir => satir.IsGunu, iptal);
        var projection = await baglam.RaporTeslimatGunler.AsNoTracking()
            .Where(satir => satir.IsletmeId == isletmeId)
            .ToDictionaryAsync(satir => satir.IsGunu, iptal);

        var farklar = new List<UyumKalemi>();
        foreach (var gun in beklenenler.Keys.Union(projection.Keys).Order())
        {
            var anahtar = gun.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var beklenen = beklenenler.GetValueOrDefault(gun);
            var gercek = projection.GetValueOrDefault(gun);
            if (beklenen is null || gercek is null)
            {
                farklar.Add(new UyumKalemi(
                    anahtar, "satir", beklenen is null ? "yok" : "var", gercek is null ? "yok" : "var"));
                continue;
            }

            farklar.AddRange(Alanlar
                .Where(alan => !alan.Deger(beklenen).Equals(alan.Deger(gercek)))
                .Select(alan => new UyumKalemi(
                    anahtar, alan.Alan, Metin(alan.Deger(beklenen)), Metin(alan.Deger(gercek)))));
        }

        return farklar;
    }

    private static string Metin(object deger) => deger is DateTimeOffset zaman
        ? zaman.ToString("O", CultureInfo.InvariantCulture)
        : Convert.ToString(deger, CultureInfo.InvariantCulture)!;

    private static string DetayMetni(IEnumerable<UyumKalemi> farklar)
    {
        var metin = string.Join("; ", farklar.Select(fark =>
            $"{fark.Anahtar} {fark.Alan}: kayit={fark.KayitDegeri} projection={fark.ProjectionDegeri}"));
        return metin.Length > 4000 ? $"{metin[..3996]}..." : metin;
    }
}
