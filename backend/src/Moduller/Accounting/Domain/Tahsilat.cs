namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-144 (sozlesme §2.3): musteri tahsilat makbuzu.
// Cari Alacak + kasa Giris + bu kayit ayni transaction'da yazilir
// (INV-FIN-003); iptal ters cari + ters kasa hareketiyle birlikte
// tek tx'te IptalEdildi'ye cekilir — kayit silinmez/guncellenmez.
public sealed class Tahsilat
{
    private Tahsilat(
        Guid id, Guid isletmeId, Guid musteriId, Guid kasaId, Guid vardiyaId,
        decimal tutar, TahsilatOdemeTuru odemeTuru, string belgeNo,
        Guid kaydedenKullaniciId, string idempotencyAnahtari, DateOnly isGunu)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        KasaId = kasaId;
        VardiyaId = vardiyaId;
        Tutar = tutar;
        OdemeTuru = odemeTuru;
        BelgeNo = belgeNo;
        KaydedenKullaniciId = kaydedenKullaniciId;
        IdempotencyAnahtari = idempotencyAnahtari;
        IsGunu = isGunu;
        Durum = TahsilatDurumu.Tamamlandi;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid MusteriId { get; private set; }

    public Guid KasaId { get; private set; }

    public Guid VardiyaId { get; private set; }

    public decimal Tutar { get; private set; }

    public TahsilatOdemeTuru OdemeTuru { get; private set; }

    public string BelgeNo { get; private set; } = string.Empty;

    public Guid KaydedenKullaniciId { get; private set; }

    public string IdempotencyAnahtari { get; private set; } = string.Empty;

    public DateOnly IsGunu { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    public TahsilatDurumu Durum { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public Guid? IptalEdenKullaniciId { get; private set; }

    public static Tahsilat Olustur(
        Guid isletmeId, Guid musteriId, Guid kasaId, Guid vardiyaId,
        decimal tutar, TahsilatOdemeTuru odemeTuru, string belgeNo,
        Guid kaydedenKullaniciId, string idempotencyAnahtari,
        DateOnly isGunu, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty || musteriId == Guid.Empty || kasaId == Guid.Empty ||
            vardiyaId == Guid.Empty || kaydedenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "TAHSILAT_KIMLIK: isletme, musteri, kasa, vardiya ve kaydeden " +
                "kullanici kimligi bos olamaz.", nameof(isletmeId));
        }

        if (odemeTuru == TahsilatOdemeTuru.Cari)
        {
            // Sozlesme §2.3: borc-alacak mahsup akisi bu fazda tanimli
            // degil — Cari tahsilat kararli ret koduyla reddedilir.
            throw new InvalidOperationException(
                "TAHSILAT_TUR: odeme turu Cari olamaz; mahsup akisi tanimli degildir.");
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), tutar, "TAHSILAT_TUTAR: tutar pozitif olmalidir.");
        }

        if (string.IsNullOrWhiteSpace(belgeNo) || belgeNo.Trim().Length > 32)
        {
            throw new ArgumentException(
                "TAHSILAT_BELGE: belge numarasi 1..32 karakter olmalidir.", nameof(belgeNo));
        }

        if (string.IsNullOrWhiteSpace(idempotencyAnahtari) || idempotencyAnahtari.Trim().Length > 64)
        {
            throw new ArgumentException(
                "TAHSILAT_ANAHTAR: idempotency anahtari 1..64 karakter olmalidir.",
                nameof(idempotencyAnahtari));
        }

        return new Tahsilat(
            Guid.CreateVersion7(), isletmeId, musteriId, kasaId, vardiyaId, tutar,
            odemeTuru, belgeNo.Trim(), kaydedenKullaniciId, idempotencyAnahtari.Trim(),
            isGunu)
        {
            KayitZamani = simdi.ToUniversalTime(),
        };
    }

    public void IptalEt(Guid iptalEdenKullaniciId, DateTimeOffset simdi)
    {
        if (Durum == TahsilatDurumu.IptalEdildi)
        {
            throw new InvalidOperationException(
                "TAHSILAT_DURUM: tahsilat zaten iptal edilmis (currentState=IptalEdildi).");
        }

        if (iptalEdenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "TAHSILAT_KIMLIK: iptal eden kullanici kimligi bos olamaz.",
                nameof(iptalEdenKullaniciId));
        }

        Durum = TahsilatDurumu.IptalEdildi;
        IptalZamani = simdi.ToUniversalTime();
        IptalEdenKullaniciId = iptalEdenKullaniciId;
    }
}
