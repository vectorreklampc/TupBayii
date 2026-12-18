using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Domain;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// SOT-INV-004: sayim is akisini orkestre eder. Gerekce zorunlulugu
// TenantOps politikasidir (IsletmeOperasyonAyarlari.SayimFarkiGerekceZorunlu);
// Inventory TenantOps DbContext'ine baglanmaz — cagiran katman (API)
// politikayi cozup parametre olarak verir. Uygulama, fark hareketleri +
// tutanak guncellemesini tek transaction'da commitler (INV-STK-005).
public sealed class StokSayimServisi(InventoryTenantVeritabaniBaglami baglam)
{
    public async Task<StokSayim> KaydetAsync(
        Guid isletmeId,
        Guid lokasyonId,
        IReadOnlyCollection<SayimKalemiGirdisi> kalemler,
        string? gerekce,
        CancellationToken iptal = default)
    {
        var lokasyonAktif = await baglam.StokLokasyonlar.AnyAsync(
            lokasyon => lokasyon.Id == lokasyonId
                && lokasyon.IsletmeId == isletmeId
                && lokasyon.PasiflestirmeZamani == null,
            iptal);
        if (!lokasyonAktif)
        {
            throw new InvalidOperationException(
                "STOK_LOKASYON: sayim lokasyonu bulunamadi veya pasif.");
        }

        if (kalemler.Count == 0)
        {
            throw new ArgumentException("Sayim en az bir kalem icerir.", nameof(kalemler));
        }

        var sayim = StokSayim.Olustur(isletmeId, lokasyonId, gerekce, DateTimeOffset.UtcNow);
        foreach (var girdi in kalemler)
        {
            sayim.KalemEkle(
                girdi.TupTuruId, girdi.StokDurumu, girdi.SayilanMiktar, girdi.SistemMiktari);
        }

        baglam.StokSayimlar.Add(sayim);
        await baglam.SaveChangesAsync(iptal);
        return sayim;
    }

    // Lokasyonun mevcut projection bakiyeleri — sayim satirlarinin
    // sistem_miktari snapshot'ini olusturmak icin okunur.
    public async Task<IReadOnlyList<StokBakiye>> LokasyonBakiyeleriAsync(
        Guid isletmeId, Guid lokasyonId, CancellationToken iptal = default)
    {
        return await baglam.StokBakiyeler
            .Where(bakiye => bakiye.IsletmeId == isletmeId && bakiye.LokasyonId == lokasyonId)
            .ToListAsync(iptal);
    }

    public async Task OnayaGonderAsync(
        Guid sayimId, bool gerekceZorunlu, CancellationToken iptal = default)
    {
        await using var transaction = await KilitliTransactionAsync(sayimId, iptal);
        var sayim = await YukleIleKalemlerAsync(sayimId, iptal);
        sayim.OnayaGonder(DateTimeOffset.UtcNow, gerekceZorunlu);
        await baglam.SaveChangesAsync(iptal);
        await transaction.CommitAsync(iptal);
    }

    public async Task OnaylaAsync(Guid sayimId, CancellationToken iptal = default)
    {
        await using var transaction = await KilitliTransactionAsync(sayimId, iptal);
        var sayim = await YukleIleKalemlerAsync(sayimId, iptal);
        sayim.Onayla(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync(iptal);
        await transaction.CommitAsync(iptal);
    }

    public async Task IptalEtAsync(Guid sayimId, CancellationToken iptal = default)
    {
        await using var transaction = await KilitliTransactionAsync(sayimId, iptal);
        var sayim = await YukleIleKalemlerAsync(sayimId, iptal);
        sayim.IptalEt(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync(iptal);
        await transaction.CommitAsync(iptal);
    }

    // Onayli sayimin farklarini SayimFarkDuzeltme hareketleri olarak
    // deftere yazar ve tutanagi Uygulandi yapar. Hareket anahtarlari
    // sayimdan deterministik uretilir — tekrar cagri ayni unique
    // claim'e carparak ikinci etki uretemez.
    public async Task UygulaAsync(Guid sayimId, CancellationToken iptal = default)
    {
        // Tutanak satir kilidi + transaction: kalem yazimlari sayim
        // gecisini bekler, sayim gecisi kalem yazimini bekler — fark
        // hesabi kalemlerin guncel snapshot'i uzerinden yapilir.
        await using var transaction = await KilitliTransactionAsync(sayimId, iptal);
        var sayim = await YukleIleKalemlerAsync(sayimId, iptal);
        // Erken kapi: hareket yazim denemesinden once durum zorlanir —
        // aksi halde iptal/uygulanmis sayimda bakiye degisikligi veya
        // unique-anahtar cakismasiyle basarisiz olunur (temiz red yerine).
        if (sayim.Durum != SayimDurumu.Onaylandi)
        {
            throw new InvalidOperationException(
                $"SAYIM_DURUM: uygulama Onaylandi durumu gerektirir, {sayim.Durum} durumunda.");
        }

        var yazici = new StokHareketYazici(baglam);
        foreach (var kalem in sayim.Kalemler.Where(kalem => kalem.Fark != 0))
        {
            // Anahtar 64 karakter limitine sigar; kalem kimligi (tup turu +
            // durum) tam degerin SHA-256 ozetiyle kodlanir — v7 kimlik
            // oneki zaman damgasi tasidigindan kisaltma ayni dilimdeki
            // turleri cakistirabilirdi.
            var ozet = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(
                        $"{kalem.TupTuruId:N}:{kalem.StokDurumu}")))[..24]
                .ToLowerInvariant();
            var anahtar = $"sayim:{sayim.Id:N}:{ozet}";
            if (kalem.Fark > 0)
            {
                await yazici.YazAsync(
                    sayim.IsletmeId, kalem.TupTuruId, HareketTuru.SayimFarkDuzeltme,
                    null, null, sayim.LokasyonId, kalem.StokDurumu, kalem.Fark,
                    anahtar, cancellationToken: iptal);
            }
            else
            {
                await yazici.YazAsync(
                    sayim.IsletmeId, kalem.TupTuruId, HareketTuru.SayimFarkDuzeltme,
                    sayim.LokasyonId, kalem.StokDurumu, null, null, -kalem.Fark,
                    anahtar, cancellationToken: iptal);
            }
        }

        sayim.UygulamaTamamlandi(DateTimeOffset.UtcNow);
        await baglam.SaveChangesAsync(iptal);
        await transaction.CommitAsync(iptal);
    }

    // Sayim satirini FOR UPDATE kilitler — eszamanli mutasyonlar ve
    // kalem trigger'inin FOR SHARE okumasi bu kilitle serilestirilir.
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction>
        KilitliTransactionAsync(Guid sayimId, CancellationToken iptal)
    {
        var transaction = await baglam.Database.BeginTransactionAsync(iptal);
        await baglam.Database.ExecuteSqlAsync(
            $"SELECT 1 FROM tup.stok_sayim WHERE id = {sayimId} FOR UPDATE", iptal);
        return transaction;
    }

    private async Task<StokSayim> YukleIleKalemlerAsync(Guid sayimId, CancellationToken iptal)
    {
        return await baglam.StokSayimlar
            .Include(sayim => sayim.Kalemler)
            .SingleOrDefaultAsync(sayim => sayim.Id == sayimId, iptal)
            ?? throw new InvalidOperationException(
                $"SAYIM_BULUNAMADI: {sayimId} kimlikli sayim yok.");
    }
}

public sealed record SayimKalemiGirdisi(
    Guid TupTuruId, StokDurumu StokDurumu, int SayilanMiktar, int SistemMiktari);
