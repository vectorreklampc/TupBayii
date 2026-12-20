namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143 (sozlesme §2.3): tahsilat makbuzu tek yonlu
// kapanir; IptalEdildi terminaldir.
public enum TahsilatDurumu
{
    Tamamlandi,

    IptalEdildi,
}
