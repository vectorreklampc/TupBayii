namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-143 (sozlesme §2.2): kasa hareket ledger kaydi — kasa
// bakiyesinin tek authoritative kaynagidir. Append-only: tamamlanmis kayit
// guncellenip silinemez (DB trigger); duzeltme TersKayitOlustur ile bagli
// ters satir birakir (INV-FIN-002). Beklenen kasa kayitlardan turetilir;
// SayimFarki turu beklenen turetimine dahil edilmez (mutabakat kaydi).
public sealed class KasaHareket
{
    public const int BelgeNoAzamiUzunlugu = 32;
    public const int AciklamaAzamiUzunlugu = 300;
    public const int IdempotencyAnahtariAzamiUzunlugu = 64;

    private KasaHareket(
        Guid id, Guid isletmeId, Guid kasaId, Guid? vardiyaId, KasaHareketYonu yon,
        decimal tutar, KasaHareketTuru turu, string? odemeTuru, string? belgeNo, string? aciklama,
        string idempotencyAnahtari, Guid? tersKayitId, DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        Id = id;
        IsletmeId = isletmeId;
        KasaId = kasaId;
        VardiyaId = vardiyaId;
        Yon = yon;
        Tutar = tutar;
        Turu = turu;
        OdemeTuru = odemeTuru;
        BelgeNo = belgeNo;
        Aciklama = aciklama;
        IdempotencyAnahtari = idempotencyAnahtari;
        TersKayitId = tersKayitId;
        IsGunu = isGunu;
        KayitZamani = kayitZamani;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid KasaId { get; private set; }

    // Sozlesme §2.5: yalniz SatisTahsilat turu vardiyasiz yazilabilir.
    public Guid? VardiyaId { get; private set; }

    public KasaHareketYonu Yon { get; private set; }

    public decimal Tutar { get; private set; }

    public KasaHareketTuru Turu { get; private set; }

    // Sozlesme §2.2: odeme-tasiyan turlerde Nakit/Kart/Banka, diger
    // turlerde NULL. Kart/Banka satirlari beklenen fiziksel kasanin
    // disinda kalir — yalniz mutabakat ve yontem kirilimi tasir.
    public string? OdemeTuru { get; private set; }

    // Beklenen fiziksel kasa filtresi: odeme turu tasinmayan (NULL)
    // satirlar fiziksel akistir; yalniz Nakit odeme cekmeceye girer.
    public bool NakitEtkili => OdemeTuru is null || OdemeTuru == "Nakit";

    public string? BelgeNo { get; private set; }

    public string? Aciklama { get; private set; }

    public string IdempotencyAnahtari { get; private set; }

    public Guid? TersKayitId { get; private set; }

    // Server-turetimli tenant yerel gunu (sozlesme §2.2) — gun kilidi ve
    // gun sonu bu alana baglanir.
    public DateOnly IsGunu { get; private set; }

    public DateTimeOffset KayitZamani { get; private set; }

    public bool TersKayitMi => TersKayitId is not null;

    // Sozlesme §2.6: tek-dilim pilot varsayimi — tenant yerel gunu
    // Europe/Istanbul'a gore turetilir; genis dilim destegi defer.
    private static readonly TimeZoneInfo IstanbulDilimi = IstanbulDilimiGetir();

    private static TimeZoneInfo IstanbulDilimiGetir()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Turkey Standard Time");
        }
    }

    public static DateOnly IsGunuTuret(DateTimeOffset kayitZamani) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(kayitZamani, IstanbulDilimi).DateTime);

    public static KasaHareket Olustur(
        Guid isletmeId,
        Guid kasaId,
        Guid? vardiyaId,
        KasaHareketYonu yon,
        decimal tutar,
        KasaHareketTuru turu,
        string? odemeTuru,
        string? belgeNo,
        string? aciklama,
        string idempotencyAnahtari,
        DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        if (turu is KasaHareketTuru.TersKayit or KasaHareketTuru.SayimFarki)
        {
            throw new ArgumentException(
                $"KASA_TUR: {turu} turu serbest yazima kapalidir " +
                "(ters kayit TersKayitOlustur ile, sayim farki gun sonu akisiyla uretilir).",
                nameof(turu));
        }

        if (turu != KasaHareketTuru.SatisTahsilat && vardiyaId is null)
        {
            throw new ArgumentException(
                "VARDIYA_YOK: vardiya referansi zorunludur; vardiyasiz yazim " +
                "yalniz SatisTahsilat turune taninmistir.",
                nameof(vardiyaId));
        }

        if (odemeTuru is not ("Nakit" or "Kart" or "Banka" or null))
        {
            throw new ArgumentException(
                $"KASA_ODEME: odeme turu Nakit/Kart/Banka veya null olmalidir " +
                $"(gelen={odemeTuru}).", nameof(odemeTuru));
        }

        return Yazim(isletmeId, kasaId, vardiyaId, yon, tutar, turu, odemeTuru, belgeNo, aciklama,
            idempotencyAnahtari, null, isGunu, kayitZamani);
    }

    public static KasaHareket AcilisDevirOlustur(
        Guid isletmeId,
        Guid kasaId,
        Guid vardiyaId,
        decimal devirTutari,
        string idempotencyAnahtari,
        DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        return Yazim(isletmeId, kasaId, vardiyaId, KasaHareketYonu.Giris, devirTutari,
            KasaHareketTuru.AcilisDevir, null, null, null, idempotencyAnahtari, null, isGunu,
            kayitZamani);
    }

    // Sozlesme §2.7: tersin tersi orijinal kayda degil yeni isleme tekabul
    // eder; bu fabrika yalniz terslenen kayit uzerinden uretilir.
    public static KasaHareket TersKayitOlustur(
        KasaHareket orijinal,
        string idempotencyAnahtari,
        DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        ArgumentNullException.ThrowIfNull(orijinal);

        var yon = orijinal.Yon == KasaHareketYonu.Giris
            ? KasaHareketYonu.Cikis
            : KasaHareketYonu.Giris;

        return Yazim(orijinal.IsletmeId, orijinal.KasaId, orijinal.VardiyaId, yon,
            orijinal.Tutar, KasaHareketTuru.TersKayit, orijinal.OdemeTuru, orijinal.BelgeNo,
            orijinal.Aciklama, idempotencyAnahtari, orijinal.Id, isGunu, kayitZamani);
    }

    // Sozlesme §3 (TBP-148): kapali donem duzeltmesi. TersKayit kalibi
    // ama iki farkla: satir orijinalin (kapanmis olabilen) vardiyasina
    // degil cagiranin cozdugu acik vardiyaya baglanir — kapali vardiyanin
    // kapanis snapshot'i degismez — ve belge_no DUZ-* duzeltme belge
    // numarasidir (orijinalin belgesi degil). odeme_turu orijinalinkinin
    // kopyasidir — tersledigi fiziksel/nakit-disi etkiyi geri alir.
    public static KasaHareket DuzeltmeKaydiOlustur(
        KasaHareket orijinal,
        Guid? duzeltmeVardiyaId,
        string duzeltmeBelgeNo,
        string aciklama,
        string idempotencyAnahtari,
        DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        ArgumentNullException.ThrowIfNull(orijinal);

        var yon = orijinal.Yon == KasaHareketYonu.Giris
            ? KasaHareketYonu.Cikis
            : KasaHareketYonu.Giris;

        return Yazim(orijinal.IsletmeId, orijinal.KasaId, duzeltmeVardiyaId, yon,
            orijinal.Tutar, KasaHareketTuru.TersKayit, orijinal.OdemeTuru, duzeltmeBelgeNo,
            aciklama, idempotencyAnahtari, orijinal.Id, isGunu, kayitZamani);
    }

    // Sozlesme §2.2: yalniz IGunSonuSozlesmesi'nin fark satiri icin — yon
    // cagiran tarafindan fark isaretine gore verilir.
    public static KasaHareket SayimFarkiOlustur(
        Guid isletmeId,
        Guid kasaId,
        Guid? vardiyaId,
        KasaHareketYonu yon,
        decimal tutar,
        string idempotencyAnahtari,
        DateOnly isGunu,
        DateTimeOffset kayitZamani)
    {
        return Yazim(isletmeId, kasaId, vardiyaId, yon, tutar, KasaHareketTuru.SayimFarki,
            null, null, null, idempotencyAnahtari, null, isGunu, kayitZamani);
    }

    private static KasaHareket Yazim(
        Guid isletmeId, Guid kasaId, Guid? vardiyaId, KasaHareketYonu yon, decimal tutar,
        KasaHareketTuru turu, string? odemeTuru, string? belgeNo, string? aciklama,
        string idempotencyAnahtari,
        Guid? tersKayitId, DateOnly isGunu, DateTimeOffset kayitZamani)
    {
        if (tutar <= 0)
        {
            throw new ArgumentException(
                "TUTAR_GECERSIZ: kasa hareket tutari pozitif olmalidir.", nameof(tutar));
        }

        if (belgeNo is { Length: > BelgeNoAzamiUzunlugu })
        {
            throw new ArgumentException(
                $"BELGE_NO: belge no en fazla {BelgeNoAzamiUzunlugu} karakter olabilir.",
                nameof(belgeNo));
        }

        if (aciklama is { Length: > AciklamaAzamiUzunlugu })
        {
            throw new ArgumentException(
                $"ACIKLAMA: aciklama en fazla {AciklamaAzamiUzunlugu} karakter olabilir.",
                nameof(aciklama));
        }

        if (string.IsNullOrWhiteSpace(idempotencyAnahtari) ||
            idempotencyAnahtari.Length > IdempotencyAnahtariAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"IDEMPOTENCY_KEY: anahtar 1..{IdempotencyAnahtariAzamiUzunlugu} karakter olmalidir.",
                nameof(idempotencyAnahtari));
        }

        return new KasaHareket(
            Guid.CreateVersion7(), isletmeId, kasaId, vardiyaId, yon, tutar, turu,
            odemeTuru, belgeNo, aciklama, idempotencyAnahtari, tersKayitId, isGunu, kayitZamani);
    }
}
