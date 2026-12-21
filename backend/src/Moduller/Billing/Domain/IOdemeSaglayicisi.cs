namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168 / TBP-166 sozlesmesi §3, §5: Billing'in tek provider portu.
// SM-PAY-001'in provider'a donuk yuzu — deneme baslatma, iptal, iade ve
// webhook dogrulama bu seam'den gecer; domain veya application katmani
// provider HTTP/SDK'sini dogrudan bilmez. Implementasyon Billing.Altyapi'daki
// provider adapter'idir (vendor secimi §8 defer — port sekil ve guven
// sinirlarini sabitler, kriptografi ve credential adapter'a aittir).
//
// Guven siniri: WebhookDogrulaAsync donusu kapali SaglayiciOlayDogrulamaSonucu'dur;
// yalniz Dogrulanmis/Karantina sonuclari artefakt uretebilir (ceviri noktalari
// OdemeSaglayiciOlayi.DogrulanmisSonuctanUret ve SonuctanKarantinayaAl, internal).
// Sonuc kumeleri yalniz adapter'in mint edebildigi internal-ctor'lu sealed
// class'lardir — kapali taban abstract class + private ctor ile turetmeye de
// kapalidir; modul disi kod sahte sonuc basamaz. Imza veya yuk basarisizligi
// artefakt ve state etkisi uretemez (INV-PAY-001) — ret karari koduyla cagiran
// tarafindan audit'lenir.
//
// Hata modeli (§8 standart): GeciciHata bounded-retry'a uygundur (provider
// ulasilamaz/timeout); KaliciHata yeniden denenmez — niyet gecisini etkileyen
// sonuc webhook olayi ile gelir. Port'un kendisi niyet state'ine yazamaz;
// state etkisi her zaman dogrulanmis olay artefakti uzerinden akar.
public interface IOdemeSaglayicisi
{
    // Provider'a odeme denemesi gonderir (PAY-T01/T04). Deneme kaydini
    // yaratmak ve sayaci arttirmak cagiranin transaction'idir — port yalniz
    // provider etkisini bildirir.
    Task<SaglayiciDenemeSonucu> DenemeBaslatAsync(
        OdemeDenemeIstegi istek, CancellationToken iptal = default);

    // PAY-T05: provider'a gonderilmis denemeyi provider tarafinda da kapatir.
    Task<SaglayiciKomutSonucu> DenemeIptalAsync(
        string saglayiciDenemeId, CancellationToken iptal = default);

    // PAY-T06: iade baslatir; sonuc webhook olayiyla gelir — cagri Basarili'yi
    // dogrudan Iade yapmaz.
    Task<SaglayiciKomutSonucu> IadeBaslatAsync(
        OdemeIadeIstegi istek, CancellationToken iptal = default);

    // Ham provider webhook'unu dogrular ve siniflandirir. Imza dogrulamasi
    // adapter'dadır; donus artefakt uretiminin tek girdisidir.
    Task<SaglayiciOlayDogrulamaSonucu> WebhookDogrulaAsync(
        SaglayiciOlayZarfi zarf, CancellationToken iptal = default);
}
