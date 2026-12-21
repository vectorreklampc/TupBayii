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
        Guid? niyetBeyani,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlayIslemeDurumu islemeDurumu,
        OdemeOlaySonucu sonuc,
        string? saglayiciDenemeId,
        DateTimeOffset alinmaZamani)
    {
        Id = id;
        OdemeNiyetiId = odemeNiyetiId;
        NiyetBeyani = niyetBeyani;
        SaglayiciOlayId = saglayiciOlayId;
        OlayTipi = olayTipi;
        SaglayiciOlayZamani = saglayiciOlayZamani;
        IslemeDurumu = islemeDurumu;
        Sonuc = sonuc;
        SaglayiciDenemeId = saglayiciDenemeId;
        AlinmaZamani = alinmaZamani;
    }

    public Guid Id { get; private set; }

    // Olayin eslestigi niyet; bilinmiyorsa karantina kaydi null tasir.
    public Guid? OdemeNiyetiId { get; private set; }

    // Payload'daki ham niyet kimligi — dogrulanmamis beyandir, FK degildir.
    // Dedup-binding'in degismez parcasi: ayni olay id farkli beyanla tekrar
    // gelirse icerik uyusmazligidir; DB cozumunun degismesi replay'i bozamaz.
    public Guid? NiyetBeyani { get; private set; }

    public string SaglayiciOlayId { get; private set; }

    public string OlayTipi { get; private set; }

    // Provider'in bildirdigi olay zamani — INV-PAY-002 sira korumasinin temeli.
    public DateTimeOffset SaglayiciOlayZamani { get; private set; }

    public OdemeOlayIslemeDurumu IslemeDurumu { get; private set; }

    // Adapter'in provider olay tipinden siniflandirdigi domain sonucu;
    // Bilinmiyor hicbir gecisi tetikleyemez (sozlesme §5 kural 5).
    public OdemeOlaySonucu Sonuc { get; private set; }

    // Provider'in bildirdigi deneme referansi — dedup-binding'in parcasi:
    // ayni olay id farkli deneme referansiyla tekrar gelirse uyusmazliktur.
    public string? SaglayiciDenemeId { get; private set; }

    public DateTimeOffset AlinmaZamani { get; private set; }

    // Niyeti bilinen dogrulanmis olay — Bekliyor olarak yazilir. Islendi bu
    // yoldan uretilemez; olayin state'e uygulanma kaniti ancak basarili bir
    // OdemeNiyeti gecisidir (IslendiIsaretle, internal). Private uretim: tek
    // cagiran DogrulanmisSonuctanUret'tir — artefakt ancak adapter'in
    // dogrulama sonucundan dogabilir (§5, DogrulanmisTenantBaglami emsali).
    private static OdemeSaglayiciOlayi Kaydet(
        Guid odemeNiyetiId,
        Guid? niyetBeyani,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlaySonucu sonuc,
        string? saglayiciDenemeId,
        DateTimeOffset alinmaZamani)
    {
        Dogrula(saglayiciOlayId, olayTipi, sonuc);
        return new OdemeSaglayiciOlayi(
            Guid.CreateVersion7(),
            odemeNiyetiId,
            niyetBeyani,
            saglayiciOlayId,
            olayTipi,
            saglayiciOlayZamani.ToUniversalTime(),
            OdemeOlayIslemeDurumu.Bekliyor,
            sonuc,
            saglayiciDenemeId,
            alinmaZamani.ToUniversalTime());
    }

    // Sira bilinmeyen veya niyete eslenemeyen olay — karantina; hicbir gecisi
    // tetikleyemez, gorunur kalir ve operator cozumune birakilir (sozlesme §5).
    // Cagiranlar: DogrulanmisSonuctanUret (Karantina dali) ve
    // SonuctanKarantinayaAl (DB-tabanli karantina seam'i).
    private static OdemeSaglayiciOlayi KarantinayaAl(
        Guid? odemeNiyetiId,
        Guid? niyetBeyani,
        string saglayiciOlayId,
        string olayTipi,
        DateTimeOffset saglayiciOlayZamani,
        OdemeOlaySonucu sonuc,
        string? saglayiciDenemeId,
        DateTimeOffset alinmaZamani)
    {
        Dogrula(saglayiciOlayId, olayTipi, sonuc);
        return new OdemeSaglayiciOlayi(
            Guid.CreateVersion7(),
            odemeNiyetiId,
            niyetBeyani,
            saglayiciOlayId,
            olayTipi,
            saglayiciOlayZamani.ToUniversalTime(),
            OdemeOlayIslemeDurumu.SirasiBelirsiz,
            sonuc,
            saglayiciDenemeId,
            alinmaZamani.ToUniversalTime());
    }

    // TBP-168: dogrulama sonucundan artefakt ureten ceviri noktasi — adapter
    // (Billing.Altyapi) webhook dogrulamasini IOdemeSaglayicisi.
    // WebhookDogrulaAsync ile yapar ve sonucu buraya verir. ImzaGecersiz ve
    // YukGecersiz artefakt uretmez (INV-PAY-001); Dogrulanmis niyetId
    // zorunludur — adapter veri'de tasimiyorsa TBP-169 inbox'unun saglayici
    // denemesinden cozdugu eslenenNiyetId kullanilir; iki kaynak celisirse
    // fail-closed (kanit celiskisi sessiz cozulmez).
    // Karantina dali da yalniz eslenenNiyetId'yi baglar — adapter'in bildirdigi
    // beyan DB'de dogrulanmadan artefakta baglanamaz; yetim niyet
    // fk_odeme_saglayici_olayi_niyet ihlaliyle karantina kaydini imkansiz
    // kilardi (SonuctanKarantinayaAl ile ayni dogrulanmis-bag kurali).
    internal static OdemeSaglayiciOlayi? DogrulanmisSonuctanUret(
        SaglayiciOlayDogrulamaSonucu sonuc, DateTimeOffset alinmaZamani,
        Guid? eslenenNiyetId = null)
    {
        ArgumentNullException.ThrowIfNull(sonuc);
        if (eslenenNiyetId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(eslenenNiyetId));
        }

        return sonuc switch
        {
            SaglayiciOlayDogrulamaSonucu.Dogrulanmis d =>
                Kaydet(ZorunluNiyet(d.Veri, eslenenNiyetId), d.Veri.OdemeNiyetiId,
                    d.Veri.SaglayiciOlayId,
                    d.Veri.OlayTipi, d.Veri.SaglayiciOlayZamani, d.Veri.Sonuc,
                    d.Veri.SaglayiciDenemeId, alinmaZamani),
            SaglayiciOlayDogrulamaSonucu.Karantina k =>
                KarantinayaAl(KarantinaNiyeti(k.Veri, eslenenNiyetId), k.Veri.OdemeNiyetiId,
                    k.Veri.SaglayiciOlayId,
                    k.Veri.OlayTipi, k.Veri.SaglayiciOlayZamani, k.Veri.Sonuc,
                    k.Veri.SaglayiciDenemeId, alinmaZamani),
            SaglayiciOlayDogrulamaSonucu.ImzaGecersiz or SaglayiciOlayDogrulamaSonucu.YukGecersiz =>
                null,
            _ => throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: tanimlanmamis dogrulama sonucu {sonuc.GetType().Name}."),
        };
    }

    // TBP-169/170 seam'i: adapter Dogrulanmis/Karantina donduktan sonra
    // inbox'un Master DB kontrolu yetim niyeti veya §5.3 sira belirsizligi
    // bulabilir — olay state'e uygulanamaz ama gorunur kalir: SirasiBelirsiz
    // artefakt olarak saklanir, operator cozumune birakilir. Imza/yuk
    // gecersizligi artefaktsiz kalir (neden audit'te tutulur).
    // dogrulanmisNiyetId yalniz DB'de dogrulanmis bagdir: null gecilmesi
    // "guvenli bag yok" demektir — payload beyani artefakta baglanamaz,
    // yetim niyet fk_odeme_saglayici_olayi_niyet ihlaliyle kaydi imkansiz
    // kilardi.
    internal static OdemeSaglayiciOlayi? SonuctanKarantinayaAl(
        SaglayiciOlayDogrulamaSonucu sonuc, DateTimeOffset alinmaZamani,
        Guid? dogrulanmisNiyetId = null)
    {
        ArgumentNullException.ThrowIfNull(sonuc);
        if (dogrulanmisNiyetId == Guid.Empty)
        {
            throw new ArgumentException("Odeme niyeti kimligi bos olamaz.", nameof(dogrulanmisNiyetId));
        }

        return sonuc switch
        {
            SaglayiciOlayDogrulamaSonucu.Dogrulanmis d =>
                KarantinayaAl(KarantinaNiyeti(d.Veri, dogrulanmisNiyetId), d.Veri.OdemeNiyetiId,
                    d.Veri.SaglayiciOlayId,
                    d.Veri.OlayTipi, d.Veri.SaglayiciOlayZamani, d.Veri.Sonuc,
                    d.Veri.SaglayiciDenemeId, alinmaZamani),
            SaglayiciOlayDogrulamaSonucu.Karantina k =>
                KarantinayaAl(KarantinaNiyeti(k.Veri, dogrulanmisNiyetId), k.Veri.OdemeNiyetiId,
                    k.Veri.SaglayiciOlayId,
                    k.Veri.OlayTipi, k.Veri.SaglayiciOlayZamani, k.Veri.Sonuc,
                    k.Veri.SaglayiciDenemeId, alinmaZamani),
            SaglayiciOlayDogrulamaSonucu.ImzaGecersiz or SaglayiciOlayDogrulamaSonucu.YukGecersiz =>
                null,
            _ => throw new InvalidOperationException(
                $"PAY_OLAY_GECERSIZ: tanimlanmamis dogrulama sonucu {sonuc.GetType().Name}."),
        };
    }

    // Karantina artefakti yalniz DB'de dogrulanmis niyeti baglar; beyan ile
    // dogrulanan celisirse fail-closed (kanit celiskisi sessiz cozulmez).
    private static Guid? KarantinaNiyeti(DogrulanmisSaglayiciOlayVerisi veri, Guid? dogrulanmisNiyetId)
    {
        if (veri.OdemeNiyetiId is { } beyan && dogrulanmisNiyetId is { } dogrulanan && beyan != dogrulanan)
        {
            throw new InvalidOperationException(
                "PAY_OLAY_GECERSIZ: adapter niyeti ile dogrulanmis niyet celisiyor.");
        }

        return dogrulanmisNiyetId;
    }

    // Adapter'in bildirdigi niyet ile inbox'un saglayici denemesinden cozdugu
    // niyet arasindaki tutarlilik — ikisi de dolu ve farkliysa fail-closed:
    // celiskili kanit state'e uygulanamaz.
    private static Guid? EslenenNiyet(DogrulanmisSaglayiciOlayVerisi veri, Guid? eslenenNiyetId)
    {
        if (veri.OdemeNiyetiId is { } veriNiyet && eslenenNiyetId is { } cozulen && veriNiyet != cozulen)
        {
            throw new InvalidOperationException(
                "PAY_OLAY_GECERSIZ: adapter niyeti ile saglayici denemesi eslemesi celisiyor.");
        }

        return veri.OdemeNiyetiId ?? eslenenNiyetId;
    }

    private static Guid ZorunluNiyet(DogrulanmisSaglayiciOlayVerisi veri, Guid? eslenenNiyetId) =>
        EslenenNiyet(veri, eslenenNiyetId)
        ?? throw new InvalidOperationException(
            "PAY_OLAY_GECERSIZ: dogrulanmis olay icin niyet kimligi zorunludur; eslenemeyen olay Karantina sonucudur.");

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

    private static void Dogrula(string saglayiciOlayId, string olayTipi, OdemeOlaySonucu sonuc)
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

        if (!Enum.IsDefined(sonuc))
        {
            throw new ArgumentException(
                $"PAY_OLAY_SONUC_GECERSIZ: tanimlanmamis olay sonucu {sonuc}.", nameof(sonuc));
        }
    }
}
