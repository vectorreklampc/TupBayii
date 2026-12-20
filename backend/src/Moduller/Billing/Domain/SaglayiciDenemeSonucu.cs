namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168: provider deneme cagrisinin kapali sonuc kumesi. Abstract class +
// private ctor: kume disaridan turetme ve mint'e kapalidir — sonuclari yalniz
// adapter (Billing.Altyapi) uretir (SaglayiciOlayDogrulamaSonucu emsali).
// Kabul: provider denemeyi kabul etti, referansi dondu — sonuc webhook ile gelir.
// GeciciHata: provider ulasilamaz/timeout — bounded retry uygulanabilir;
//   bilinmeyen commit sonucunda kor tekrar yerine idempotency sorgusu gerekir.
// KaliciHata: provider ret — yeniden denemez; niyet sonucu event beklenmeden
//   adapter raporunun kararli hata olarak donmesi cagiranin kararidir.
public abstract class SaglayiciDenemeSonucu
{
    private SaglayiciDenemeSonucu() { }

    public sealed class Kabul : SaglayiciDenemeSonucu
    {
        internal Kabul(string saglayiciDenemeId)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(saglayiciDenemeId);
            SaglayiciDenemeId = saglayiciDenemeId;
        }

        public string SaglayiciDenemeId { get; }
    }

    public sealed class GeciciHata : SaglayiciDenemeSonucu
    {
        internal GeciciHata(string kod, string? mesaj = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(kod);
            Kod = kod;
            Mesaj = mesaj;
        }

        public string Kod { get; }

        public string? Mesaj { get; }
    }

    public sealed class KaliciHata : SaglayiciDenemeSonucu
    {
        internal KaliciHata(string kod, string? mesaj = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(kod);
            Kod = kod;
            Mesaj = mesaj;
        }

        public string Kod { get; }

        public string? Mesaj { get; }
    }
}
