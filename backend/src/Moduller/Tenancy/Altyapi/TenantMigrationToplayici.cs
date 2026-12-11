using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-68 / ADR-016: migration kuyrugunun tur bazli kosucusu. Tek cagri uc fazdir:
//   1) kurtarma — Calisiyor'da kalmis ve kirasi dolmus isler (coken calistiricinin
//      biraktiklari) MIG_KIRA_DOLDU ile Hatali'ye dusurulur; fiziksel is idempotent
//      oldugundan tekrar kosulmasi guvenlidir.
//   2) siniflandirma — Hatali isler deneme limitine gore ayrilir: limit dolmadiysa
//      TekrarKuyrugaAl (sonraki claim FIFO'da yerini korur), dolmussa
//      MIG_DENEME_LIMITI_ASILDI ile Basarisiz — bounded retry, kor tekrar yok.
//   3) isleme — TopluBoyutu'na kadar is atomik claim'lenip tek tek uygulanir;
//      isler arasi IsArasiBekleme throttle'dir.
// Bir tenant'in basarisizligi digerinin sonucu olarak gizlenmez: her is kendi
// claim/sonuc satirini tasir. Reclaim'de xmin kaybettiren yarista
// DbUpdateConcurrencyException yukselir — tur fail-closed kesilir, sessizce ezilmez.
public sealed class TenantMigrationToplayici(
    MasterVeritabaniBaglami baglam,
    TenantMigrationIsleyici isleyici,
    TimeProvider zaman,
    TenantMigrationToplayiciSecenekleri secenekler)
{
    public const string HataKoduKiraDoldu = "MIG_KIRA_DOLDU";
    public const string HataKoduDenemeAsildi = "MIG_DENEME_LIMITI_ASILDI";

    public async Task<TenantMigrationTurSonucu> TurIsleAsync(
        string yonetimBaglantiDizesi,
        ITenantMigrationUygulayici uygulayici,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(yonetimBaglantiDizesi);
        ArgumentNullException.ThrowIfNull(uygulayici);

        var kurtarilan = await KirasiDolmusIsleriKurtarAsync(cancellationToken)
            .ConfigureAwait(false);
        var (yenidenKuyrulanan, basarisizYapilan) = await HataliIsleriSiniflandirAsync(cancellationToken)
            .ConfigureAwait(false);

        var islenen = 0;
        var beklenmeyenHata = 0;
        // Tur butcesi deneme sayisidir: basarili is + beklenmeyen hata toplami
        // TopluBoyutu'nu astiginda tur biter — surekli hata veren sistemde
        // dongu sinirsiz claim denemesi yapamaz.
        while (islenen + beklenmeyenHata < secenekler.TopluBoyutu)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ProvisioningDurumu? durum;
            try
            {
                durum = await isleyici.SiradakiIsiIsleAsync(
                        yonetimBaglantiDizesi, uygulayici, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (DbUpdateConcurrencyException)
            {
                // xmin kaybettiren yaris sessizce ezilemez — tur fail-closed kesilir.
                throw;
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Is basina izolasyon: tek isin istisnasi (or. claim sonrasi
                // SaveChanges/concurrency hatasi) turu kesip sonraki isleri
                // islenmemis birakamaz. Is Calisiyor'da kalir; kira dolunca
                // kurtarma fazinda tekrar gorulur — kor tekrar degil, bounded.
                // Tracker kalan takili varlik durumunun sonraki item'i
                // kirletmesin diye temizlenir.
                baglam.ChangeTracker.Clear();
                beklenmeyenHata++;
                continue;
            }

            if (durum is null)
            {
                break;
            }

            islenen++;
            if (islenen < secenekler.TopluBoyutu && secenekler.IsArasiBekleme > TimeSpan.Zero)
            {
                await Task.Delay(secenekler.IsArasiBekleme, zaman, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        return new TenantMigrationTurSonucu(
            kurtarilan, yenidenKuyrulanan, basarisizYapilan, islenen, beklenmeyenHata);
    }

    // Calisiyor'da takilmis kirasi dolmus isleri kurtarir. GuncellemeZamani kira
    // suresinden eskiyse sahibi cokmus kabul edilir — tek legal kurtarma kenari
    // Calisiyor->Hatali'dir, bu da deneme sayacini tuketir: toplanabilir siniri
    // siniflandirma fazindaki MaxDeneme belirler.
    private async Task<int> KirasiDolmusIsleriKurtarAsync(CancellationToken cancellationToken)
    {
        var esik = zaman.GetUtcNow() - secenekler.KiraSuresi;
        var takilanlar = await baglam.Set<TenantMigrationIsi>()
            .Where(isi => isi.Durum == ProvisioningDurumu.Calisiyor && isi.GuncellemeZamani < esik)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (takilanlar.Count == 0)
        {
            return 0;
        }

        var simdi = zaman.GetUtcNow();
        foreach (var isi in takilanlar)
        {
            isi.HataIleDusur(HataKoduKiraDoldu, simdi);
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return takilanlar.Count;
    }

    // Hatali isleri yeniden kuyrular ya da terminal Basarisiz yapar. Sinir
    // DenemeSayisi'dir: HataIleDusur sayaci artirir, sayac MaxDeneme'ye ulasmis
    // is icin claim bir daha uretilemez.
    private async Task<(int YenidenKuyrulanan, int BasarisizYapilan)> HataliIsleriSiniflandirAsync(
        CancellationToken cancellationToken)
    {
        var hatalilar = await baglam.Set<TenantMigrationIsi>()
            .Where(isi => isi.Durum == ProvisioningDurumu.Hatali)
            .OrderBy(isi => isi.GuncellemeZamani)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (hatalilar.Count == 0)
        {
            return (0, 0);
        }

        var simdi = zaman.GetUtcNow();
        var yenidenKuyrulanan = 0;
        var basarisizYapilan = 0;
        foreach (var isi in hatalilar)
        {
            if (isi.DenemeSayisi >= secenekler.MaxDeneme)
            {
                isi.BasarisizYap(HataKoduDenemeAsildi, simdi);
                basarisizYapilan++;
            }
            else
            {
                isi.TekrarKuyrugaAl(simdi);
                yenidenKuyrulanan++;
            }
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (yenidenKuyrulanan, basarisizYapilan);
    }
}
