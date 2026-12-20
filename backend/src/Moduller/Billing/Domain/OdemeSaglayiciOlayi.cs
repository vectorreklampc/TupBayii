namespace TupBayiProje.Moduller.Billing.Domain;

// SOT-BIL-001 / TBP-166 §5: imzasi dogrulanmis provider olayi append-only
// tutulur. saglayici_olay_id UNIQUE dedup anahtaridir (INV-PAY-002); ayni olay
// ikinci kez islenemez. Imzasi dogrulanmamis olay bu tabloya yazilmaz —
// ret karari audit'e gider. Olay icerigi (olay id, tip, zamani, sonuc)
// degismezdir; isleme_durumu tek yonlu tuketim isaretidir — Islendi yalniz
// OdemeNiyeti'nin basarili gecisi uretebilir, Kaydet ile uretilemez.
public sealed class OdemeSaglayiciOlayi
{
    public const int MaksimumOlayIdUzunlugu = 256;
    public const int MaksimumOlayTipiUzunlugu = 128;

    private OdemeSaglayiciOlayi(
        Guid id,
        Guid? odemeNiyetiId,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlayIslemeDurumu islemeDurumu,
        OdemeOlaySonucu sonuc,
        DateTimeOffset alinmaZamani)
    {
        Id = id;
        OdemeNiyetiId = odemeNiyetiId;
        SaglayiciOlayId = saglayiciOlayId;
        OlayTipi = olayTipi;
        SaglayiciOlayZamani = saglayiciOlayZamani;
        IslemeDurumu = islemeDurumu;
        Sonuc = sonuc;
        AlinmaZamani = alinmaZamani;
    }

    public Guid Id { get; private set; }

    // Olayin eslestigi niyet; bilinmiyorsa karantina kaydi null tasir.
    public Guid? OdemeNiyetiId { get; private set; }

    public string SaglayiciOlayId { get; private set; }

    public string OlayTipi { get; private set; }

    // Provider'in bildirdigi olay zamani — INV-PAY-002 sira korumasinin temeli.
    public DateTimeOffset SaglayiciOlayZamani { get; private set; }

    public OdemeOlayIslemeDurumu IslemeDurumu { get; private set; }

    // Adapter'in provider olay tipinden siniflandirdigi domain sonucu;
    // Bilinmiyor hicbir gecisi tetikleyemez (sozlesme §5 kural 5).
    public OdemeOlaySonucu Sonuc { get; private set; }

    public DateTimeOffset AlinmaZamani { get; private set; }

    // Niyeti bilinen dogrulanmis olay — Bekliyor olarak yazilir. Islendi bu
    // yoldan uretilemez; olayin state'e uygulanma kaniti ancak basarili bir
    // OdemeNiyeti gecisidir (IslendiIsaretle, internal). Internal uretim:
    // artefakti yalniz imza dogrulayan adapter yolu basabilir (§5) — modul
    // disindan cagrilamaz (DogrulanmisTenantBaglami emsali).
    internal static OdemeSaglayiciOlayi Kaydet(
        Guid odemeNiyetiId,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlaySonucu sonuc,
        DateTimeOffset alinmaZamani)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        Dogrula(saglayiciOlayId, olayTipi);
        return new OdemeSaglayiciOlayi(
            Guid.CreateVersion7(),
            odemeNiyetiId,
            saglayiciOlayId,
            olayTipi,
            saglayiciOlayZamani.ToUniversalTime(),
            OdemeOlayIslemeDurumu.Bekliyor,
            sonuc,
            alinmaZamani.ToUniversalTime());
    }

    // Sira bilinmeyen veya niyete eslenemeyen olay — karantina; hicbir gecisi
    // tetikleyemez, gorunur kalir ve operator cozumune birakilir (sozlesme §5).
    internal static OdemeSaglayiciOlayi KarantinayaAl(
        Guid? odemeNiyetiId,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlaySonucu sonuc,
        DateTimeOffset alinmaZamani)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(odemeNiyetiId));
        }

        Dogrula(saglayiciOlayId, olayTipi);
        return new OdemeSaglayiciOlayi(
            Guid.CreateVersion7(),
            odemeNiyetiId,
            saglayiciOlayId,
            olayTipi,
            saglayiciOlayZamani.ToUniversalTime(),
            OdemeOlayIslemeDurumu.SirasiBelirsiz,
            sonuc,
            alinmaZamani.ToUniversalTime());
    }

    // Yalniz domain icinde cagrilir: niyet gecisi basariyla tamamlandiginda olay
    // tuketildi olarak isaretlenir. Bekliyor disindaki durumdan cagri tanimli
    // degildir — ayni olayin ikinci kez kanit kullanilmasini engeller.
    internal void IslendiIsaretle()
    {
        if (IslemeDurumu != OdemeOlayIslemeDurumu.Bekliyor)
        {
            throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: {IslemeDurumu} durumundaki olay islenemez.");
        }

        IslemeDurumu = OdemeOlayIslemeDurumu.Islendi;
    }

    private static void Dogrula(string saglayiciOlayId, string olayTipi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(saglayiciOlayId);
        if (saglayiciOlayId.Length > MaksimumOlayIdUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_OLAY_ID_GECERSIZ: olay kimligi {MaksimumOlayIdUzunlugu} karakteri asamaz.",
                nameof(saglayiciOlayId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(olayTipi);
        if (olayTipi.Length > MaksimumOlayTipiUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_OLAY_TIPI_GECERSIZ: olay tipi {MaksimumOlayTipiUzunlugu} karakteri asamaz.", nameof(olayTipi));
        }
    }
}
