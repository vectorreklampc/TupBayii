namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// TBP-158 / SOT-SYN-001 / ADR-008: offline zarf aliminin server otoritesi.
// Sirayla: komutId dedupe (replay), idempotencyKey dedupe (replay veya
// IDEMPOTENCY_CONFLICT), kapali alan/tip/revizyon dogrulamasi, tenant +
// actor + cihaz yeniden dogrulamasi, (tenant, cihaz) sira ilerletme ve
// bosluk izi. Karar kaydi append-only'dir — tekrar cagrisi ayni sonucu
// replay eder, ikinci etki uretmez.
//
// dogrulanmisKullaniciId istek zamaninda cozulmus session sahibidir;
// zarf.ActorKullaniciId ile esit degilse zarf YETKI ile reddedilir.
// Tenant beyani, DogrulanmisTenantBaglami'nin tasidigi tenant'tan
// farkliysa TENANT_UYUMSUZ ile reddedilir.
public interface ISenkronKomutSozlesmesi
{
    Task<SenkronKomutSonuc> KomutAlAsync(
        SenkronZarf zarf,
        Guid dogrulanmisKullaniciId,
        CancellationToken iptal = default);
}
