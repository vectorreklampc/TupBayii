namespace TupBayiProje.Moduller.Sync.Domain;

// Sozlesme §2/§4: komut kaydinin terminal durum kumesi — kapalidir.
// Kabul: intake katmani dedupe/format/yeniden-dogrulama kapisini gecti;
// domain dispatch sonucu ayri katmandir (TBP-160/162).
public enum SenkronKomutDurumu
{
    KabulEdildi = 0,
    Rejected = 1,
    Conflicted = 2,
}
