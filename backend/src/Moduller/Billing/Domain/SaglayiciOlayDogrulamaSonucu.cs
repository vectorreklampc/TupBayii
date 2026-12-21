namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168 / §5: webhook dogrulamasinin kapali sonuc kumesi — artefakt
// uretiminin tek girdisi. Abstract class + private ctor tercih edildi:
// record taban sentezlenen protected copy ctor disariya turetme acardi;
// private tek kurucuyla kume gercekten kapali kalir — varyantlar yalniz
// bu dosyada tanimlidir ve internal ctor'lari yalniz adapter
// (Billing.Altyapi) sonuc mint edebilir. Get-only alanlar kurcalamaya
// kapalidir.
//
// ImzaGecersiz: imza dogrulanamadi — artefakt ve state etkisi yok
//   (INV-PAY-001). Kod guvenli siniflandirmadir (or. IMZA_EKSIK,
//   IMZA_UYUSMUYOR, ZAMAN_PENCERESI_DISI); ret karari cagiran tarafindan
//   audit'lenir (INV-AUD-003).
// YukGecersiz: imza gecerli ama govde ayrıştirilamadi veya zorunlu alanlar
//   eksik — artefakt uretmez; ImzaGecersiz'den ayri bir audit sinifidir.
// Dogrulanmis: imza gecerli ve olay niyete eslendi — Bekliyor artefakti
//   uretilir; state'e uygulanmasi niyet gecislerinin kanit zorlamasina
//   tabidir.
// Karantina: imza gecerli ama olay niyete eslenemedi veya sira bilinmiyor —
//   SirasiBelirsiz artefakti; sessiz uygulanmaz, operator cozumune birakilir.
public abstract class SaglayiciOlayDogrulamaSonucu
{
    private SaglayiciOlayDogrulamaSonucu() { }

    public sealed class ImzaGecersiz : SaglayiciOlayDogrulamaSonucu
    {
        internal ImzaGecersiz(string kod)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(kod);
            Kod = kod;
        }

        public string Kod { get; }
    }

    public sealed class YukGecersiz : SaglayiciOlayDogrulamaSonucu
    {
        internal YukGecersiz(string neden)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(neden);
            Neden = neden;
        }

        public string Neden { get; }
    }

    public sealed class Dogrulanmis : SaglayiciOlayDogrulamaSonucu
    {
        internal Dogrulanmis(DogrulanmisSaglayiciOlayVerisi veri)
        {
            ArgumentNullException.ThrowIfNull(veri);
            Veri = veri;
        }

        public DogrulanmisSaglayiciOlayVerisi Veri { get; }
    }

    public sealed class Karantina : SaglayiciOlayDogrulamaSonucu
    {
        internal Karantina(DogrulanmisSaglayiciOlayVerisi veri, string neden)
        {
            ArgumentNullException.ThrowIfNull(veri);
            ArgumentException.ThrowIfNullOrWhiteSpace(neden);
            Veri = veri;
            Neden = neden;
        }

        public DogrulanmisSaglayiciOlayVerisi Veri { get; }

        public string Neden { get; }
    }
}
