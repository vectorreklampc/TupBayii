namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-145 (sozlesme §2.4): operasyonel gider kaydi.
// Bu kayit + kasa GiderOdemesi cikis hareketi ayni transaction'da
// yazilir (INV-FIN-003); iptal ters kasa hareketiyle birlikte tek
// tx'te IptalEdildi'ye cekilir — kayit silinmez/guncellenmez.
// Gider icin belge numarasi uretilmez (sozlesme §5 defer).
public sealed class Gider
{
    private Gider(
        Guid id, Guid isletmeId, Guid kasaId, Guid vardiyaId,
        GiderTuru turu, decimal tutar, string? aciklama,
        Guid kaydedenKullaniciId, string idempotencyAnahtari, DateOnly isGunu)
    {
        Id = id;
        IsletmeId = isletmeId;
        KasaId = kasaId;
        VardiyaId = vardiyaId;
        Turu = turu;
        Tutar = tutar;
        Aciklama = aciklama;
        KaydedenKullaniciId = kaydedenKullaniciId;
        IdempotencyAnahtari = idempotencyAnahtari;
        IsGunu = isGunu;
        Durum = GiderDurumu.Kaydedildi;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid KasaId { get; private set; }

    public Guid VardiyaId { get; private set; }

    public GiderTuru Turu { get; private set; }

    public decimal Tutar { get; private set; }

    public string? Aciklama { get; private set; }

    public Guid KaydedenKullaniciId { get; private set; }

    public string IdempotencyAnahtari { get; private set; } = string.Empty;

    public DateOnly IsGunu { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    public GiderDurumu Durum { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public Guid? IptalEdenKullaniciId { get; private set; }

    public static Gider Olustur(
        Guid isletmeId, Guid kasaId, Guid vardiyaId,
        GiderTuru giderTuru, decimal tutar, string? aciklama,
        Guid kaydedenKullaniciId, string idempotencyAnahtari,
        DateOnly isGunu, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty || kasaId == Guid.Empty ||
            vardiyaId == Guid.Empty || kaydedenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "GIDER_KIMLIK: isletme, kasa, vardiya ve kaydeden kullanici " +
                "kimligi bos olamaz.", nameof(isletmeId));
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), tutar, "GIDER_TUTAR: tutar pozitif olmalidir.");
        }

        var temizAciklama = aciklama?.Trim();
        if (temizAciklama?.Length > 200)
        {
            throw new ArgumentException(
                "GIDER_ACIKLAMA: aciklama en fazla 200 karakter olmalidir.", nameof(aciklama));
        }

        if (string.IsNullOrEmpty(temizAciklama))
        {
            temizAciklama = null;
        }

        // Sozlesme §2.4: serbest tur 'Diger' aciklama zorunlulugu tasir.
        if (giderTuru == GiderTuru.Diger && temizAciklama is null)
        {
            throw new ArgumentException(
                "GIDER_ACIKLAMA: Diger turu icin aciklama zorunludur.", nameof(aciklama));
        }

        if (string.IsNullOrWhiteSpace(idempotencyAnahtari) || idempotencyAnahtari.Trim().Length > 64)
        {
            throw new ArgumentException(
                "GIDER_ANAHTAR: idempotency anahtari 1..64 karakter olmalidir.",
                nameof(idempotencyAnahtari));
        }

        return new Gider(
            Guid.CreateVersion7(), isletmeId, kasaId, vardiyaId, giderTuru, tutar,
            temizAciklama, kaydedenKullaniciId, idempotencyAnahtari.Trim(), isGunu)
        {
            KayitZamani = simdi.ToUniversalTime(),
        };
    }

    public void IptalEt(Guid iptalEdenKullaniciId, DateTimeOffset simdi)
    {
        if (Durum == GiderDurumu.IptalEdildi)
        {
            throw new InvalidOperationException(
                "GIDER_DURUM: gider kaydi zaten iptal edilmis (currentState=IptalEdildi).");
        }

        if (iptalEdenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "GIDER_KIMLIK: iptal eden kullanici kimligi bos olamaz.",
                nameof(iptalEdenKullaniciId));
        }

        Durum = GiderDurumu.IptalEdildi;
        IptalZamani = simdi.ToUniversalTime();
        IptalEdenKullaniciId = iptalEdenKullaniciId;
    }
}
