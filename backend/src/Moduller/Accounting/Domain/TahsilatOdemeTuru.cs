namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-144 (sozlesme §2.3): tahsilat odeme turu kapali
// kumesi. Cari borc-alacak mahsup etkisidir — tahsilat degildir; bu
// fazda makbuz olarak yazilamaz (TAHSILAT_TUR ret).
public enum TahsilatOdemeTuru
{
    Nakit,

    Kart,

    Banka,

    Cari,
}
