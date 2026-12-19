namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-132 / SOT-ORD-002 + sozlesme 2.2: dispatch gorevi — bir siparisin
// kurye+arac atama isi. Siparis basina en fazla bir AKTIF gorev
// (Bekliyor|Atandi) DB'nin ux_gorev_siparis_aktif kisitiyla korunur;
// check-then-act yok. Atama aninda kurye, arac, arac stok lokasyonu ve
// gerekli kapasite snapshot'lanir — sonradan degismez (veri katmani
// trg_gorev_kilit).
// Atama idempotency'si turetilmis dogal anahtardir: gorev zaten Atandi
// ve ayni (kurye, arac) isteniyorsa replay; farkli atama ATAMA_CAKISMA.
public sealed class TeslimatGorevi
{
    private static readonly Dictionary<GorevDurumu, GorevDurumu[]> Gecisler =
        new Dictionary<GorevDurumu, GorevDurumu[]>
        {
            [GorevDurumu.Bekliyor] = [GorevDurumu.Atandi, GorevDurumu.Iptal],
            [GorevDurumu.Atandi] =
                [GorevDurumu.Tamamlandi, GorevDurumu.Iptal, GorevDurumu.Basarisiz],
        };

    private TeslimatGorevi(Guid id, Guid isletmeId, Guid siparisId)
    {
        Id = id;
        IsletmeId = isletmeId;
        SiparisId = siparisId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid SiparisId { get; private set; }

    public GorevDurumu Durum { get; private set; }

    // Identity `kullanici` kimligine mantiksal referans — tenant DB ile
    // Master DB arasinda fiziksel FK kurulamaz (kullanici_sube_atamasi
    // kalibi); atama aninda snapshot'lanir.
    public Guid? KuryeId { get; private set; }

    // Fleet `arac` kaydina bilesik FK (isletme_id, arac_id).
    public Guid? AracId { get; private set; }

    // Inventory `stok_lokasyon` (turu='Arac') snapshot'i — yukleme/
    // teslimat hareketleri bu id'yi kullanir (sozlesme 1: lokasyon
    // id'leri gorev snapshot'indan gelir).
    public Guid? AracLokasyonId { get; private set; }

    // Atama aninda siparis kalemlerinden hesaplanan brut yuk (kg) —
    // uygunluk sorgusunun girdisi ve snapshot'i.
    public decimal? GerekliKapasiteKg { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Terminal duruma giris zamani (Tamamlandi | Iptal | Basarisiz)
    public DateTimeOffset? KapanisZamani { get; private set; }

    // Arac-iade kapanis zamani (TBP-138 / sozlesme 2.5) — tur
    // donusunde sayim kapanisi yapildiginin write-once kaydi; durum
    // kumesinden ayri reconcile alanidir.
    public DateTimeOffset? IadeKapanisZamani { get; private set; }

    public static TeslimatGorevi BekleyenOlustur(
        Guid isletmeId, Guid siparisId, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (siparisId == Guid.Empty)
        {
            throw new ArgumentException("Siparis kimligi bos olamaz.", nameof(siparisId));
        }

        var gorev = new TeslimatGorevi(Guid.CreateVersion7(), isletmeId, siparisId)
        {
            Durum = GorevDurumu.Bekliyor,
            OlusturmaZamani = simdi.ToUniversalTime(),
            GuncellemeZamani = simdi.ToUniversalTime(),
        };
        return gorev;
    }

    // Atama snapshot'i — yalniz Bekliyor durumundan ve gecis zamani
    // olusturmadan eski olamaz (Siparis.DurumDegistir kalibi).
    public void Ata(
        Guid kuryeId,
        Guid aracId,
        Guid aracLokasyonId,
        decimal gerekliKapasiteKg,
        DateTimeOffset simdi)
    {
        if (Durum != GorevDurumu.Bekliyor)
        {
            throw new InvalidOperationException(
                $"GOREV_DURUM: {Durum} durumundaki gorev atanamaz.");
        }

        if (kuryeId == Guid.Empty)
        {
            throw new ArgumentException("Kurye kimligi bos olamaz.", nameof(kuryeId));
        }

        if (aracId == Guid.Empty)
        {
            throw new ArgumentException("Arac kimligi bos olamaz.", nameof(aracId));
        }

        if (aracLokasyonId == Guid.Empty)
        {
            throw new ArgumentException(
                "Arac lokasyon kimligi bos olamaz.", nameof(aracLokasyonId));
        }

        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "GOREV_ZAMAN: atama zamani olusturma zamanindan once olamaz.");
        }

        KuryeId = kuryeId;
        AracId = aracId;
        AracLokasyonId = aracLokasyonId;
        GerekliKapasiteKg = gerekliKapasiteKg;
        DurumDegistirIci(GorevDurumu.Atandi, utc);
    }

    // Kapali gecis haritasi — gecersiz gecis state ve yan etki
    // birakmadan kararli GOREV_DURUM hatasi firlatir.
    public void DurumDegistir(GorevDurumu yeniDurum, DateTimeOffset simdi)
    {
        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "GOREV_ZAMAN: gecis zamani olusturma zamanindan once olamaz.");
        }

        DurumDegistirIci(yeniDurum, utc);
    }

    // Arac-iade kapanisi (TBP-138): yalniz terminal gorev icin
    // yazilir (arac turu isi bitmeden iade kapanisi olmaz);
    // yazilmis kapanis ikinci kez degismez — replay no-op.
    public void IadeyiKapat(DateTimeOffset simdi)
    {
        if (Durum is GorevDurumu.Bekliyor or GorevDurumu.Atandi)
        {
            throw new InvalidOperationException(
                $"GOREV_DURUM: {Durum} durumundaki gorevin iadesi kapatilamaz " +
                "(terminal gorev gerekir).");
        }

        if (IadeKapanisZamani is not null)
        {
            return;
        }

        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "GOREV_ZAMAN: iade kapanis zamani olusturma zamanindan once olamaz.");
        }

        IadeKapanisZamani = utc;
        GuncellemeZamani = utc;
    }

    private void DurumDegistirIci(GorevDurumu yeniDurum, DateTimeOffset utc)
    {
        var gecerli = Gecisler.TryGetValue(Durum, out var hedefler) &&
            Array.Exists(hedefler, hedef => hedef == yeniDurum);
        if (!gecerli)
        {
            throw new InvalidOperationException(
                $"GOREV_DURUM: {Durum} -> {yeniDurum} gecisi kapali kumede degil.");
        }

        Durum = yeniDurum;
        GuncellemeZamani = utc;
        if (yeniDurum is GorevDurumu.Tamamlandi or GorevDurumu.Iptal
            or GorevDurumu.Basarisiz)
        {
            KapanisZamani = utc;
        }
    }
}
