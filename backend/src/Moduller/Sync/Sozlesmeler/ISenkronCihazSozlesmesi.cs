namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// Sozlesme §8: offline cihaz lisans gate'i TBP-172'ye ertelendi; bu
// fazda yalniz cihaz kayit dogrulamasi zorlanir. Kayit otoritesi Sync'in
// tenant-DB kaynagidir (senkron_cihaz); provisioning akisi bu contract'i
// cagirir. Zarf alimi kayitli ve aktif olmayan cihazi CIHAZ ile reddeder.
public interface ISenkronCihazSozlesmesi
{
    // Idempotent: cihaz zaten kayitliysa ve aktifse no-op; pasifse
    // tekrar aktiflestirilmez — revoke tek yonludur (CIHAZ ret'inin
    // geri alinmamasi icin kayit yenileme akisi ayri karardir).
    Task CihazKaydetAsync(Guid cihazId, CancellationToken iptal = default);

    // Revoke: cihaz artik zarf gonderemez; kaydi korunur (audit).
    Task CihazPasiflestirAsync(Guid cihazId, CancellationToken iptal = default);
}
