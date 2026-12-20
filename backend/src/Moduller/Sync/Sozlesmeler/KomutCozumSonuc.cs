namespace TupBayiProje.Moduller.Sync.Sozlesmeler;

// TBP-160 / sozlesme §4: domain cozumleyicisinin dondurebilecegi
// sonuclar — kapali hiyerarsidir. "Merge" veya "sessiz duzeltme"
// varyanti bilerek yoktur: finans/stok etkili cakisma icin otomatik
// merge sozlesmede yasaktir; cozulemeyen cakisma `Conflict` ile
// Conflicted -> Conflict Review akisina teslim edilir.
//
// `Islendi`: domain komutu kendi kurallariyla uyguladi.
// `Ret`: domain kurali reddi (terminal; cozum icin yeni zarf gerekir).
// `Conflict`: cakisma cozulemedi (or. FIYAT_UYUMSUZ) — kullanici
// karari bekler; komut Conflicted'da terminal kalir, ledger
// degistirilmez (ADR-009).
public abstract record KomutCozumSonuc
{
    private KomutCozumSonuc() { }

    public sealed record Islendi : KomutCozumSonuc;

    public sealed record Ret(string Kod, string? Mesaj = null) : KomutCozumSonuc;

    public sealed record Conflict(string Kod, string? Mesaj = null) : KomutCozumSonuc;
}
