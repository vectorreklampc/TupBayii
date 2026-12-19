namespace TupBayiProje.Moduller.Delivery.Domain;

// TBP-134 / SOT-DEL-001 + sozlesme 2.3: teslimat denemesi — teslimat
// aggregate'inin alt kaydi. Bir teslimatta ayni anda en fazla bir
// Acik|Yolda denemesi bulunur (ux_deneme_teslimat_aktif). Basarisiz
// deneme terminal kalir; retry yeni deneme sira'siyla acilir.
// neden_kodu kapali kumedir (MUSTERI_YOK, ADRES_HATALI, ODEME_REDDI,
// DIGER) — BasarisizBildir (TBP-137) yazar; serbest metin state degil.
public sealed class TeslimatDenemesi
{
    private static readonly Dictionary<DenemeDurumu, DenemeDurumu[]> Gecisler =
        new Dictionary<DenemeDurumu, DenemeDurumu[]>
        {
            [DenemeDurumu.Acik] = [DenemeDurumu.Yolda, DenemeDurumu.IptalEdildi],
            [DenemeDurumu.Yolda] =
                [DenemeDurumu.TeslimEdildi, DenemeDurumu.Basarisiz,
                    DenemeDurumu.IptalEdildi],
            [DenemeDurumu.TeslimEdildi] = [],
            [DenemeDurumu.Basarisiz] = [],
            [DenemeDurumu.IptalEdildi] = [],
        };

    private TeslimatDenemesi(Guid id, Guid isletmeId, Guid teslimatId, int sira)
    {
        Id = id;
        IsletmeId = isletmeId;
        TeslimatId = teslimatId;
        Sira = sira;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Teslimat aggregate kokune bilesik FK (isletme_id, teslimat_id).
    public Guid TeslimatId { get; private set; }

    // Teslimat icindeki deneme numarasi — 1'den baslar, her retry'da
    // artar (ux_deneme_teslimat_sira).
    public int Sira { get; private set; }

    public DenemeDurumu Durum { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Terminal duruma giris zamani (TeslimEdildi | Basarisiz |
    // IptalEdildi).
    public DateTimeOffset? KapanisZamani { get; private set; }

    // Basarisiz denemenin kapali-kume neden kodu (TBP-137
    // BasarisizBildir yazar); diger durumlarda NULL kalir.
    public string? NedenKodu { get; private set; }

    // Kurye serbest notu — neden kodunun yerine gecmez.
    public string? NotMetni { get; private set; }

    // Teslim kaniti: musteriden alinan bos tup adedi (TBP-135 —
    // sozlesme 2.4 adim 5 "teslim kanitini saklar"). TeslimEdildi
    // disinda NULL kalir; MusteridenBosAlim hareketlerinin toplamiyla
    // bire bir yazilir.
    public int? AlinanBosAdet { get; private set; }

    internal static TeslimatDenemesi AcikOlustur(
        Guid isletmeId, Guid teslimatId, int sira, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (teslimatId == Guid.Empty)
        {
            throw new ArgumentException("Teslimat kimligi bos olamaz.", nameof(teslimatId));
        }

        if (sira < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(sira), "DENEME_SIRA: deneme numarasi 1'den kucuk olamaz.");
        }

        return new TeslimatDenemesi(Guid.CreateVersion7(), isletmeId, teslimatId, sira)
        {
            Durum = DenemeDurumu.Acik,
            OlusturmaZamani = simdi.ToUniversalTime(),
            GuncellemeZamani = simdi.ToUniversalTime(),
        };
    }

    // Teslim kaniti + Yolda -> TeslimEdildi tek domain adimi: alinan
    // bos adedi ve kurye notu denemeye islenir, durum TeslimEdildi
    // yapilir. Yalniz Yolda denemede cagrilir (kapali kume zaten
    // zorlar); negatif adet kararli DENEME_KANIT ret kodu uretir.
    public void TeslimEt(DateTimeOffset simdi, int alinanBosAdet, string? notMetni)
    {
        if (alinanBosAdet < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(alinanBosAdet),
                "DENEME_KANIT: alinan bos adet negatif olamaz.");
        }

        if (Durum != DenemeDurumu.Yolda)
        {
            throw new InvalidOperationException(
                $"DENEME_DURUM: {Durum} durumundaki deneme teslim " +
                "edilemez (currentState=" + Durum + ").");
        }

        AlinanBosAdet = alinanBosAdet;
        if (notMetni is not null)
        {
            NotMetni = notMetni;
        }

        DurumDegistir(DenemeDurumu.TeslimEdildi, simdi);
    }

    // BasarisizBildir (TBP-137 / sozlesme 2.3): yalniz aktif (Yolda)
    // denemeyi kapali-kume neden koduyla Basarisiz yapar — teslimat
    // Yolda'da kalir, Orders'a sonuc bildirilmez, stok hareketi
    // uretilmez. Neden kodu zorunludur ve BasarisizlikNedeni
    // kumesindendir; gecersiz neden DENEME_NEDEN, Yolda disi deneme
    // DENEME_DURUM ret kodu uretir. Basarisiz deneme terminaldir —
    // sonraki adim DenemeTekrarla (yeni deneme) veya TeslimatiKapat.
    public void BasarisizBildir(string nedenKodu, string? notMetni, DateTimeOffset simdi)
    {
        ArgumentNullException.ThrowIfNull(nedenKodu);
        if (!BasarisizlikNedeni.GecerliMi(nedenKodu))
        {
            throw new ArgumentException(
                $"DENEME_NEDEN: '{nedenKodu}' basarisizlik neden kumesinde " +
                "degil.", nameof(nedenKodu));
        }

        if (Durum != DenemeDurumu.Yolda)
        {
            throw new InvalidOperationException(
                $"DENEME_DURUM: {Durum} durumundaki deneme basarisiz " +
                "bildirilemez (currentState=" + Durum + ").");
        }

        NedenKodu = nedenKodu;
        if (notMetni is not null)
        {
            NotMetni = notMetni;
        }

        DurumDegistir(DenemeDurumu.Basarisiz, simdi);
    }

    // IptalEt (TBP-137 / sozlesme 3 iptal agaci): acik deneme
    // IptalEdildi olur — gorev/siparis iptalinde cagiranin tek tx'ine
    // katilir. Stok hareketi veya sonuc bildirimi uretmez.
    public void IptalEt(DateTimeOffset simdi) =>
        DurumDegistir(DenemeDurumu.IptalEdildi, simdi);

    // Kapali gecis haritasi — gecersiz gecis state ve yan etki
    // birakmadan kararli DENEME_DURUM hatasi firlatir
    // (Teslimat.DurumDegistir kalibi).
    public void DurumDegistir(DenemeDurumu yeniDurum, DateTimeOffset simdi)
    {
        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "DENEME_ZAMAN: gecis zamani olusturma zamanindan once olamaz.");
        }

        var gecerli = Gecisler.TryGetValue(Durum, out var hedefler) &&
            Array.Exists(hedefler, hedef => hedef == yeniDurum);
        if (!gecerli)
        {
            throw new InvalidOperationException(
                $"DENEME_DURUM: {Durum} -> {yeniDurum} gecisi kapali kumede degil.");
        }

        Durum = yeniDurum;
        GuncellemeZamani = utc;
        if (yeniDurum is DenemeDurumu.TeslimEdildi or DenemeDurumu.Basarisiz
            or DenemeDurumu.IptalEdildi)
        {
            KapanisZamani = utc;
        }
    }
}
