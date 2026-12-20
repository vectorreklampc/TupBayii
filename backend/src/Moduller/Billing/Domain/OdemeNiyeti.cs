namespace TupBayiProje.Moduller.Billing.Domain;

// SOT-BIL-001 / SM-PAY-001: odeme niyeti ve odeme state'i Master DB'de tek otoritedir.
// State yalniz dogrulanmis saglayici olayi veya tanimli command ile degisir
// (INV-PAY-001); public setter yoktur, joker gecis yoktur. Basarili'den tek
// tanimli cikis Iade'dir (PAY-T06); iade abonelik state'ini geri almaz.
public sealed class OdemeNiyeti
{
    public const string HataKoduGecisGecersiz = "PAY_GECIS_GECERSIZ";
    public const int MaksimumIdempotencyKeyUzunlugu = 256;
    public const int ParaBirimiUzunlugu = 3;

    private static readonly Dictionary<OdemeNiyetiDurumu, OdemeNiyetiDurumu[]> GecisGrafigi =
        new Dictionary<OdemeNiyetiDurumu, OdemeNiyetiDurumu[]>
        {
            // TBP-166 §2.4: Beklemede -> Islemede (PAY-T01 ilk deneme), Iptal (T05).
            // Islemede -> Basarili/Basarisiz (T02/T03 dogrulanmis olay), Iptal (T05).
            // Basarisiz -> Islemede (T04 yeni deneme), Iptal (T05). Basarili -> Iade (T06).
            [OdemeNiyetiDurumu.Beklemede] = [OdemeNiyetiDurumu.Islemede, OdemeNiyetiDurumu.Iptal],
            [OdemeNiyetiDurumu.Islemede] = [OdemeNiyetiDurumu.Basarili, OdemeNiyetiDurumu.Basarisiz, OdemeNiyetiDurumu.Iptal],
            [OdemeNiyetiDurumu.Basarisiz] = [OdemeNiyetiDurumu.Islemede, OdemeNiyetiDurumu.Iptal],
            [OdemeNiyetiDurumu.Basarili] = [OdemeNiyetiDurumu.Iade],
            [OdemeNiyetiDurumu.Iptal] = [],
            [OdemeNiyetiDurumu.Iade] = [],
        };

    private OdemeNiyeti(
        Guid id,
        Guid abonelikId,
        decimal tutar,
        string paraBirimi,
        string idempotencyKey,
        DateTimeOffset olusturmaZamani)
    {
        Id = id;
        AbonelikId = abonelikId;
        Tutar = tutar;
        ParaBirimi = paraBirimi;
        IdempotencyKey = idempotencyKey;
        Durum = OdemeNiyetiDurumu.Beklemede;
        DenemeSayisi = 0;
        OlusturmaZamani = olusturmaZamani;
        GuncellemeZamani = olusturmaZamani;
    }

    public Guid Id { get; private set; }

    public Guid AbonelikId { get; private set; }

    public decimal Tutar { get; private set; }

    public string ParaBirimi { get; private set; }

    // Intent'ten gelen anahtar; retry katmani yeni key uretmez (INV-FIN-004 kalibi).
    // UNIQUE kisit ile atomik claim yapilir (check-then-act yok).
    public string IdempotencyKey { get; private set; }

    public OdemeNiyetiDurumu Durum { get; private set; }

    public int DenemeSayisi { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static OdemeNiyeti Baslat(
        Guid abonelikId,
        decimal tutar,
        string paraBirimi,
        string idempotencyKey,
        DateTimeOffset simdi)
    {
        if (abonelikId == Guid.Empty)
        {
            throw new ArgumentException("Abonelik kimligi bos olamaz.", nameof(abonelikId));
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(tutar), "PAY_TUTAR_GECERSIZ: tutar pozitif olmali.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(paraBirimi);
        if (paraBirimi.Length != ParaBirimiUzunlugu || !paraBirimi.All(char.IsAsciiLetterUpper))
        {
            throw new ArgumentException(
                "PAY_PARA_BIRIMI_GECERSIZ: ISO 4217 buyuk harf 3 karakter beklenir.", nameof(paraBirimi));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(idempotencyKey);
        if (idempotencyKey.Length > MaksimumIdempotencyKeyUzunlugu)
        {
            throw new ArgumentException(
                $"PAY_IDEMPOTENCY_GECERSIZ: anahtar {MaksimumIdempotencyKeyUzunlugu} karakteri asamaz.",
                nameof(idempotencyKey));
        }

        return new OdemeNiyeti(
            Guid.CreateVersion7(), abonelikId, tutar, paraBirimi, idempotencyKey, simdi.ToUniversalTime());
    }

    // PAY-T01/T04: deneme provider'a gonderildi — sayac ayni transaction'da artar.
    public void DenemeyeGonder(DateTimeOffset simdi)
    {
        GecisYap(OdemeNiyetiDurumu.Islemede, simdi);
        DenemeSayisi++;
    }

    // PAY-T02: dogrulanmis success olayi. Kanit parametresi zorunludur — olay
    // artefakti bu niyete ait, henuz tuketilmemis (Bekliyor) Basari sonuclu
    // olmali; odeme_saglayici_olayi tablosuna yalniz imzasi dogrulanmis olay
    // yazilir (sozlesme §5), dolayisiyla parametresiz cagri odeme kaniti olmadan
    // Basarili'ye gecemez (INV-PAY-001). Gecis basarili olunca olay Islendi'ye
    // isaretlenir — ayni olay ikinci kez kanit kullanilamaz.
    public void BasariliYap(OdemeSaglayiciOlayi dogrulanmisOlay, DateTimeOffset simdi) =>
        KanitliGecisYap(dogrulanmisOlay, OdemeOlaySonucu.Basari, OdemeNiyetiDurumu.Basarili, simdi);

    // PAY-T03: dogrulanmis failure olayi; yeni deneme PAY-T04 ile mumkun.
    public void BasarisizYap(OdemeSaglayiciOlayi dogrulanmisOlay, DateTimeOffset simdi) =>
        KanitliGecisYap(dogrulanmisOlay, OdemeOlaySonucu.Basarisizlik, OdemeNiyetiDurumu.Basarisiz, simdi);

    // PAY-T05: iptal — gonderilmis deneme provider tarafinda da kapatilir.
    public void IptalEt(DateTimeOffset simdi) => GecisYap(OdemeNiyetiDurumu.Iptal, simdi);

    // PAY-T06: dogrulanmis refund — Basarili'den tek tanimli cikis.
    public void IadeEt(OdemeSaglayiciOlayi dogrulanmisOlay, DateTimeOffset simdi) =>
        KanitliGecisYap(dogrulanmisOlay, OdemeOlaySonucu.Iade, OdemeNiyetiDurumu.Iade, simdi);

    private void KanitliGecisYap(
        OdemeSaglayiciOlayi olay, OdemeOlaySonucu beklenenSonuc, OdemeNiyetiDurumu hedef, DateTimeOffset simdi)
    {
        OlayKanitiniDogrula(olay, beklenenSonuc);
        GecisYap(hedef, simdi);
        olay.IslendiIsaretle();
    }

    private void OlayKanitiniDogrula(OdemeSaglayiciOlayi olay, OdemeOlaySonucu beklenenSonuc)
    {
        ArgumentNullException.ThrowIfNull(olay);
        if (olay.OdemeNiyetiId != Id
            || olay.IslemeDurumu != OdemeOlayIslemeDurumu.Bekliyor
            || olay.Sonuc != beklenenSonuc)
        {
            throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: gecis bu niyete ait tuketilmemis {beklenenSonuc} sonuclu dogrulanmis olay gerektirir.");
        }
    }

    private void GecisYap(OdemeNiyetiDurumu hedef, DateTimeOffset simdi)
    {
        if (!GecisGrafigi.TryGetValue(Durum, out var hedefler) || !hedefler.Contains(hedef))
        {
            throw new InvalidOperationException(
                $"{HataKoduGecisGecersiz}: {Durum} durumundan {hedef} durumuna gecis tanimli degil.");
        }

        Durum = hedef;
        GuncellemeZamani = simdi.ToUniversalTime();
    }
}
