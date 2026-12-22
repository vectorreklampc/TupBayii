using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Licensing.Domain;
using TupBayiProje.Moduller.Licensing.Sozlesmeler;

namespace TupBayiProje.Moduller.Licensing.Altyapi;

// Sozlesme §4 erisim matrisinin tek karar noktasi: lisans + cihaz state'i
// Master DB'den okunur (SOT-DEV-001/SOT-LIC-001). Cihaz kaydi yok veya
// Aktif degilse DEV_REVOKED (asli state'i sizdirmaz); lisans yoksa LIC_YOK.
// Lisans durumu matris disi gorunen sette (Beklemede) kapalidir — LIC_EXPIRED
// olarak kararli ret uretir (fail-closed, serbest yazim yok).
public sealed class LisansDenetimi(LicensingMasterVeritabaniBaglami baglam) : ILisansDenetimiSozlesmesi
{
    public const string KodSuspended = "LIC_SUSPENDED";
    public const string KodExpired = "LIC_EXPIRED";
    public const string KodYok = "LIC_YOK";
    public const string KodDevRevoked = "DEV_REVOKED";

    public async Task<LisansDenetimSonucu> ErisimKontrolAsync(
        Guid tenantId, Guid cihazId, CancellationToken iptal = default)
    {
        // Cihazdan lisansa inilir: tenant'in gecmiste GeriAlindi lisanlari
        // kalabilir; cihazin bagli oldugu lisans kararin otoritesidir.
        var lisansVar = await baglam.Set<Lisans>().AsNoTracking()
            .AnyAsync(l => l.TenantId == tenantId, iptal).ConfigureAwait(false);
        if (!lisansVar)
        {
            return LisansDenetimSonucu.Ret(KodYok);
        }

        var cihaz = await baglam.Set<Cihaz>().AsNoTracking()
            .Where(c => c.Id == cihazId && c.TenantId == tenantId)
            .Select(c => new { c.Durum, c.LisansId })
            .SingleOrDefaultAsync(iptal).ConfigureAwait(false);
        if (cihaz is null)
        {
            return LisansDenetimSonucu.Ret(KodDevRevoked);
        }

        var lisansDurumu = await baglam.Set<Lisans>().AsNoTracking()
            .Where(l => l.Id == cihaz.LisansId)
            .Select(l => (LisansDurumu?)l.Durum)
            .SingleAsync(iptal).ConfigureAwait(false);
        // Aski cascade'i cihazi da askiya alir; lisans karari once gelir —
        // aksi halde LIC_SUSPENDED DEV_REVOKED ile maskelenirdi.
        if (lisansDurumu != LisansDurumu.Aktif)
        {
            return LisansDenetimSonucu.Ret(lisansDurumu == LisansDurumu.Askida ? KodSuspended : KodExpired);
        }

        return cihaz.Durum == CihazDurumu.Aktif
            ? LisansDenetimSonucu.TamErisim
            : LisansDenetimSonucu.Ret(KodDevRevoked);
    }
}
