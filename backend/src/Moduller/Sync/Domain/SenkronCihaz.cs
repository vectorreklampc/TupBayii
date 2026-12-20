namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §8: bu fazda lisans gate'i TBP-172'ye ertelendi; zorlanan tek
// sey cihaz kayit dogrulamasidir. Sync'in kendi tenant-DB kaydi — kayitli
// ve aktif olmayan cihazdan gelen zarf CIHAZ koduyla reddedilir.
public sealed class SenkronCihaz
{
    private SenkronCihaz() { } // EF Core

    public SenkronCihaz(Guid cihazId, DateTimeOffset kayitZamani)
    {
        CihazId = cihazId;
        Aktif = true;
        KayitZamani = kayitZamani;
    }

    public Guid CihazId { get; private set; }

    public bool Aktif { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    // Revoke senaryosu: pasiflestirme geri alinmaz (yeniden kayit gerekir).
    public void Pasiflestir() => Aktif = false;
}
