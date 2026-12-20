namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-145 (sozlesme §2.4): gider kaydi tek yonlu gecis
// yapar — Kaydedildi -> IptalEdildi; iptal edilmis kayit immutable'dir.
public enum GiderDurumu
{
    Kaydedildi,
    IptalEdildi,
}
