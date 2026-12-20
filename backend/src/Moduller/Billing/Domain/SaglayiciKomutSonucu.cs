namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168: iade/iptal gibi kimliksiz provider komutlarinin kapali sonuc
// kumesi. Gerceklesen domain etkisi webhook olayi ile gelir; Tamam yalniz
// provider'in komutu kabul ettigini bildirir. Abstract class + private ctor:
// kume disaridan turetme ve mint'e kapalidir — sonuclari yalniz adapter
// (Billing.Altyapi) uretir (SaglayiciOlayDogrulamaSonucu emsali).
public abstract class SaglayiciKomutSonucu
{
    private SaglayiciKomutSonucu() { }

    public sealed class Tamam : SaglayiciKomutSonucu
    {
        internal Tamam() { }
    }

    public sealed class GeciciHata : SaglayiciKomutSonucu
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

    public sealed class KaliciHata : SaglayiciKomutSonucu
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
