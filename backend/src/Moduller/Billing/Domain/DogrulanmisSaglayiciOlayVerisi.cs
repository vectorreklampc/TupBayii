namespace TupBayiProje.Moduller.Billing.Domain;

// TBP-168 / §5: imza dogrulamasindan gecmis provider olayinin domain
// gorunumu — artefakt uretiminin tek girdisi. OlayTipi provider'in ham
// string'idir (audit icin korunur); Sonuc adapter'in kapali kumeye
// siniflandirmasidir — Bilinmiyor hicbir state gecisini tetikleyemez.
// OdemeNiyetiId null ise olay niyete eslenememistir (karantina adayi).
// Internal uretim: dogrulanmis veri yalniz adapter'in (Billing.Altyapi)
// mint edebildigi bir degerdir — modul disi kod sahte "dogrulanmis" veri
// uretemez (DogrulanmisTenantBaglami emsali). Sealed class tercih edildi:
// record'un public Clone()'u ve protected copy ctor'u guven sinirini
// delerdi; tum alanlar get-only'dir.
public sealed class DogrulanmisSaglayiciOlayVerisi
{
    internal DogrulanmisSaglayiciOlayVerisi(
        Guid? odemeNiyetiId,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlaySonucu sonuc,
        string? saglayiciDenemeId = null)
    {
        if (odemeNiyetiId == Guid.Empty)
        {
            throw new ArgumentException(
                "Odeme niyeti kimligi bos olamaz; eslenemeyen olay icin null kullanilir.",
                nameof(odemeNiyetiId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(saglayiciOlayId);
        if (saglayiciOlayId.Length > OdemeSaglayiciOlayi.MaksimumOlayIdUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_OLAY_ID_GECERSIZ: olay kimligi {OdemeSaglayiciOlayi.MaksimumOlayIdUzunlugu} karakteri asamaz.",
                nameof(saglayiciOlayId));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(olayTipi);
        if (olayTipi.Length > OdemeSaglayiciOlayi.MaksimumOlayTipiUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_OLAY_TIPI_GECERSIZ: olay tipi {OdemeSaglayiciOlayi.MaksimumOlayTipiUzunlugu} karakteri asamaz.",
                nameof(olayTipi));
        }

        if (!Enum.IsDefined(sonuc))
        {
            throw new ArgumentException(
                $"PAY_OLAY_SONUC_GECERSIZ: tanimlanmamis olay sonucu {sonuc}.", nameof(sonuc));
        }

        if (saglayiciDenemeId is not null && string.IsNullOrWhiteSpace(saglayiciDenemeId))
        {
            throw new ArgumentException(
                "Saglayici deneme referansi bos olamaz; yoksa null kullanilir.",
                nameof(saglayiciDenemeId));
        }

        if (saglayiciDenemeId is { Length: > OdemeDenemesi.MaksimumSaglayiciReferansUzunlugu })
        {
            throw new ArgumentException(
                $"PAY_OLAY_DENEME_REF_GECERSIZ: referans {OdemeDenemesi.MaksimumSaglayiciReferansUzunlugu} karakteri asamaz.",
                nameof(saglayiciDenemeId));
        }

        OdemeNiyetiId = odemeNiyetiId;
        SaglayiciOlayId = saglayiciOlayId;
        OlayTipi = olayTipi;
        SaglayiciOlayZamani = saglayiciOlayZamani;
        Sonuc = sonuc;
        SaglayiciDenemeId = saglayiciDenemeId;
    }

    public Guid? OdemeNiyetiId { get; }

    public string SaglayiciOlayId { get; }

    public string OlayTipi { get; }

    public DateTimeOffset SaglayiciOlayZamani { get; }

    public OdemeOlaySonucu Sonuc { get; }

    // Olayin kapattigi provider deneme referansi (DenemeBaslatAsync Kabul
    // donusu) — TBP-169 inbox'u niyet/deneme eslemesini bununla kurar.
    public string? SaglayiciDenemeId { get; }
}
