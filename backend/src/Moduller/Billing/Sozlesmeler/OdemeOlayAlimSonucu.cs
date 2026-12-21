namespace TupBayiProje.Moduller.Billing.Sozlesmeler;

// TBP-169 / sozlesme §5: webhook alim kararinin kapali kumesi.
// Islendi: dogrulanmis olay state'e uygulandi ve artefakt tuketildi.
// Karantina: olay gorunur sekilde SirasiBelirsiz saklandi (yetim niyet,
// sira belirsizligi, uygulanamaz gecis veya bilinmeyen sonuc).
// Tekrar: ayni providerOlayId daha once islendi — idempotent replay,
// ikinci etki yok (INV-PAY-002).
// Ret: imza/yuk gecersizligi veya dedup-binding uyusmazligi — artefakt
// ve state etkisi yok (INV-PAY-001); ret karari audit'lenir.
public enum OdemeOlayAlimDurumu
{
    Islendi,
    Karantina,
    Tekrar,
    Ret,
}

public sealed class OdemeOlayAlimSonucu
{
    public OdemeOlayAlimSonucu(OdemeOlayAlimDurumu durum, string? kod = null, Guid? olayId = null)
    {
        Durum = durum;
        Kod = kod;
        OlayId = olayId;
    }

    public OdemeOlayAlimDurumu Durum { get; }

    // Ret durumunda kararli hata kodu (or. PAY_IMZA_GECERSIZ,
    // PAY_YUK_GECERSIZ, PAY_OLAY_UYUMSUZ); diger durumlarda null.
    public string? Kod { get; }

    // Persisted odeme_saglayici_olayi.id — ret durumunda null.
    public Guid? OlayId { get; }
}
