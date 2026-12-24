namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-001 / TBP-100: cari ledger kaydi — borc/alacak sonucunun tek
// authoritative kaynagidir. Append-only: tamamlanmis kayit guncellenip
// silinemez; duzeltme TersKayitOlustur ile bagli ters hareket birakir
// (INV-FIN-002). Tekrarlanabilir posting idempotency anahtari tasir
// (INV-FIN-004). Bakiye kayitlardan turetilir, burada tutulmaz (INV-FIN-001).
public sealed class CariHareket
{
    public const int BelgeNoAzamiUzunlugu = 32;
    public const int AciklamaAzamiUzunlugu = 300;
    public const int IdempotencyAnahtariAzamiUzunlugu = 64;

    // Satis, teslimat ve tahsilat posting'lerinin anahtar onekleri. Satis
    // tersi ve vade raporu belgeyi bu anahtardan tanir.
    private static readonly string[] SistemAnahtarOnekleri =
        ["satis-cari:", "satis-ters:", "tahsilat:"];

    private CariHareket(
        Guid id, Guid isletmeId, Guid musteriId, CariHareketTuru turu, decimal tutar,
        string? belgeNo, string? aciklama, string idempotencyAnahtari, Guid? tersKayitId,
        DateOnly? vadeTarihi)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        Turu = turu;
        Tutar = tutar;
        BelgeNo = belgeNo;
        Aciklama = aciklama;
        IdempotencyAnahtari = idempotencyAnahtari;
        TersKayitId = tersKayitId;
        VadeTarihi = vadeTarihi;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Customers'in musteri kimligine referans; fiziksel FK yalniz DDL'de
    // (modul sinirini asmamak icin EF iliskisi kurulmaz).
    public Guid MusteriId { get; private set; }

    public CariHareketTuru Turu { get; private set; }

    public decimal Tutar { get; private set; }

    // Belge numarasi uretimi Tenant Operations'in authoritative sozlugudur
    // (BelgeNumaraUretici); burada yalniz deger saklanir.
    public string? BelgeNo { get; private set; }

    public string? Aciklama { get; private set; }

    // INV-FIN-004: tenant icinde tekil; ayni anahtarli tekrar posting
    // ikinci etki uretmez (partial unique index).
    public string IdempotencyAnahtari { get; private set; }

    // INV-FIN-002: bu kayit bir duzeltme ise tersledigi kaydin kimligi.
    public Guid? TersKayitId { get; private set; }

    // TBP-101: borc kaydinin odeme vadesi; musteri kredi sartindaki vade
    // gununden posting aninda hesaplanir. null = vadesiz (pesin). Aging
    // dilimi bu tarihe gore turetilir (VadeAsimi.Dilim).
    public DateOnly? VadeTarihi { get; private set; }

    public bool TersKayitMi => TersKayitId is not null;

    // Istemcinin verdigi anahtar bu kumeye giremez; aksi halde elle
    // yazilan kayit bir satisin odemesi gibi islenir.
    public static bool SistemAnahtariMi(string idempotencyAnahtari) =>
        SistemAnahtarOnekleri.Any(onek =>
            idempotencyAnahtari.StartsWith(onek, StringComparison.Ordinal));

    public DateTimeOffset KayitZamani { get; private set; }

    public static CariHareket Olustur(
        Guid isletmeId,
        Guid musteriId,
        CariHareketTuru turu,
        decimal tutar,
        string? belgeNo,
        string? aciklama,
        string idempotencyAnahtari,
        DateTimeOffset simdi,
        DateOnly? vadeTarihi = null)
    {
        OrtakDogrula(isletmeId, musteriId, turu, tutar, belgeNo, aciklama, idempotencyAnahtari);
        if (vadeTarihi is not null && turu != CariHareketTuru.Borc)
        {
            throw new ArgumentException("Vade tarihi yalniz borc kaydina yazilabilir.", nameof(vadeTarihi));
        }

        var kayit = new CariHareket(
            Guid.CreateVersion7(), isletmeId, musteriId, turu, tutar,
            SerbestAlan(belgeNo, BelgeNoAzamiUzunlugu, nameof(belgeNo)),
            SerbestAlan(aciklama, AciklamaAzamiUzunlugu, nameof(aciklama)),
            idempotencyAnahtari.Trim(), null, vadeTarihi);
        kayit.KayitZamani = simdi.ToUniversalTime();
        return kayit;
    }

    // INV-FIN-002: duzeltme, orijinal kayda bagli ters hareketle yapilir.
    // Ters kaydin kendisi tekrar terslenemez (reversal-of-reversal yasak —
    // duzeltmesi gerekiyorsa yeni posting ile yapilir).
    public static CariHareket TersKayitOlustur(
        CariHareket orijinal, string idempotencyAnahtari, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(orijinal);
        if (orijinal.TersKayitMi)
        {
            throw new InvalidOperationException("Ters kayit tekrar terslenemez.");
        }

        var kayit = new CariHareket(
            Guid.CreateVersion7(),
            orijinal.IsletmeId,
            orijinal.MusteriId,
            orijinal.Turu == CariHareketTuru.Borc ? CariHareketTuru.Alacak : CariHareketTuru.Borc,
            orijinal.Tutar,
            orijinal.BelgeNo,
            orijinal.Aciklama,
            ZorunluAlan(idempotencyAnahtari, IdempotencyAnahtariAzamiUzunlugu, nameof(idempotencyAnahtari)),
            orijinal.Id,
            null);
        kayit.KayitZamani = simdi.ToUniversalTime();
        return kayit;
    }

    private static void OrtakDogrula(
        Guid isletmeId,
        Guid musteriId,
        CariHareketTuru turu,
        decimal tutar,
        string? belgeNo,
        string? aciklama,
        string idempotencyAnahtari)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (!Enum.IsDefined(turu))
        {
            throw new ArgumentOutOfRangeException(nameof(turu), turu, "Bilinmeyen cari hareket turu.");
        }

        if (tutar <= 0)
        {
            throw new ArgumentException("Hareket tutari sifirdan buyuk olmalidir.", nameof(tutar));
        }

        if (decimal.Round(tutar, 4) != tutar)
        {
            throw new ArgumentException("Hareket tutari en fazla 4 ondalik hane tasiyabilir.", nameof(tutar));
        }

        SerbestAlan(belgeNo, BelgeNoAzamiUzunlugu, nameof(belgeNo));
        SerbestAlan(aciklama, AciklamaAzamiUzunlugu, nameof(aciklama));
        ZorunluAlan(idempotencyAnahtari, IdempotencyAnahtariAzamiUzunlugu, nameof(idempotencyAnahtari));
    }

    private static string ZorunluAlan(string? deger, int azami, string alanAdi)
    {
        var normal = deger?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            throw new ArgumentException($"{alanAdi} bos olamaz.", alanAdi);
        }

        if (normal.Length > azami)
        {
            throw new ArgumentException($"{alanAdi} en fazla {azami} karakter olabilir.", alanAdi);
        }

        return normal;
    }

    private static string? SerbestAlan(string? deger, int azami, string alanAdi)
    {
        var normal = deger?.Trim();
        if (string.IsNullOrEmpty(normal))
        {
            return null;
        }

        if (normal.Length > azami)
        {
            throw new ArgumentException($"{alanAdi} en fazla {azami} karakter olabilir.", alanAdi);
        }

        return normal;
    }
}
