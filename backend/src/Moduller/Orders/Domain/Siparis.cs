namespace TupBayiProje.Moduller.Orders.Domain;

// TBP-131 / Siparis-Teslimat-Filo sahiplik sozlesmesi 2.1: siparis
// aggregate'i — telefonla hizli siparis taslaksiz, tek atomik cagriyla
// Olusturuldu durumunda dogar; musteri, teslimat adresi, musteri stok
// lokasyonu ve kalemler (fiyat snapshot'iyla) o anda sabitlenir.
// ORD-* belge numarasi olusturma tx'i icinde uretilir — rollback'te
// sayac da geri alinir (numara yanmaz).
// Durum makinesi: Olusturuldu -> Atandi -> Yolda -> (TeslimEdildi |
// Basarisiz); Olusturuldu ve Atandi'dan Iptal'a gecilir. Terminal
// durumdan cikis yok — hard-delete yasak (SOT-ORD-002).
public sealed class Siparis
{
    public const int BelgeNoAzamiUzunlugu = 16;

    public const int SiparisNotuAzamiUzunlugu = 500;

    public const int IdempotencyAnahtariAzamiUzunlugu = 128;

    public const int IstekOzetiAzamiUzunlugu = 64;

    private static readonly Dictionary<SiparisDurumu, SiparisDurumu[]> Gecisler =
        new Dictionary<SiparisDurumu, SiparisDurumu[]>
        {
            [SiparisDurumu.Olusturuldu] = [SiparisDurumu.Atandi, SiparisDurumu.Iptal],
            [SiparisDurumu.Atandi] = [SiparisDurumu.Yolda, SiparisDurumu.Iptal],
            [SiparisDurumu.Yolda] = [SiparisDurumu.TeslimEdildi, SiparisDurumu.Basarisiz],
        };

    private readonly List<SiparisKalemi> kalemler = [];

    private Siparis(
        Guid id,
        Guid isletmeId,
        Guid musteriId,
        Guid musteriAdresId,
        Guid musteriLokasyonId)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        MusteriAdresId = musteriAdresId;
        MusteriLokasyonId = musteriLokasyonId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid MusteriId { get; private set; }

    // Teslimat adresi snapshot ref'i (Customers) — bilesik FK
    // (isletme, musteri, adres) ile ayni musteriye baglanir
    public Guid MusteriAdresId { get; private set; }

    // Musterinin stok lokasyonu (Inventory) — dispatch/teslimat stok
    // etkisinin hedef tarafi
    public Guid MusteriLokasyonId { get; private set; }

    // ORD-YYYY-NNNNNN; yalniz BelgeNumaraUretici'nden gelir.
    public string BelgeNo { get; private set; } = null!;

    public SiparisDurumu Durum { get; private set; }

    // Kalem tutarlarinin olusturma anindaki toplami — tahsilat degil,
    // tahmini tutar (tahsilat teslimatta TBP-136 ile kesinlesir)
    public decimal TahminiToplam { get; private set; }

    public string? SiparisNotu { get; private set; }

    public string IdempotencyAnahtari { get; private set; } = null!;

    public string IstekOzeti { get; private set; } = null!;

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Terminal duruma giris zamani (TeslimEdildi | Basarisiz | Iptal)
    public DateTimeOffset? KapanisZamani { get; private set; }

    public IReadOnlyList<SiparisKalemi> Kalemler => kalemler;

    public static Siparis Olustur(
        Guid isletmeId,
        Guid musteriId,
        Guid musteriAdresId,
        Guid musteriLokasyonId,
        string belgeNo,
        string? siparisNotu,
        string idempotencyAnahtari,
        string istekOzeti,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (musteriAdresId == Guid.Empty)
        {
            throw new ArgumentException("Musteri adres kimligi bos olamaz.", nameof(musteriAdresId));
        }

        if (musteriLokasyonId == Guid.Empty)
        {
            throw new ArgumentException(
                "Musteri lokasyon kimligi bos olamaz.", nameof(musteriLokasyonId));
        }

        if (string.IsNullOrWhiteSpace(belgeNo) || belgeNo.Length > BelgeNoAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Belge numarasi 1-{BelgeNoAzamiUzunlugu} karakter olmalidir.", nameof(belgeNo));
        }

        if (siparisNotu is not null && siparisNotu.Length > SiparisNotuAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Siparis notu en fazla {SiparisNotuAzamiUzunlugu} karakter olabilir.",
                nameof(siparisNotu));
        }

        var siparis = new Siparis(
            Guid.CreateVersion7(), isletmeId, musteriId, musteriAdresId, musteriLokasyonId)
        {
            BelgeNo = belgeNo,
            Durum = SiparisDurumu.Olusturuldu,
            SiparisNotu = siparisNotu,
            IdempotencyAnahtari = ZorunluAlan(
                idempotencyAnahtari, IdempotencyAnahtariAzamiUzunlugu, nameof(idempotencyAnahtari)),
            IstekOzeti = ZorunluAlan(istekOzeti, IstekOzetiAzamiUzunlugu, nameof(istekOzeti)),
            OlusturmaZamani = simdi.ToUniversalTime(),
            GuncellemeZamani = simdi.ToUniversalTime(),
        };
        return siparis;
    }

    // Kalem yalniz olusturma asamasinda (durum Olusturuldu) eklenebilir;
    // sira 1'den baslayarak verilir.
    public SiparisKalemi KalemEkle(
        Guid urunId,
        Guid tupTuruId,
        int miktar,
        decimal birimFiyat,
        SiparisFiyatKaynakTuru fiyatKaynakTuru,
        Guid fiyatKaynakId)
    {
        if (Durum != SiparisDurumu.Olusturuldu)
        {
            throw new InvalidOperationException(
                "SIPARIS_KALEM: kalem yalniz siparis olusturulurken eklenebilir.");
        }

        var kalem = new SiparisKalemi(
            Id, kalemler.Count + 1, IsletmeId, urunId, tupTuruId,
            miktar, birimFiyat, fiyatKaynakTuru, fiyatKaynakId);
        kalemler.Add(kalem);
        return kalem;
    }

    public void ToplamiYenidenHesapla()
    {
        if (Durum != SiparisDurumu.Olusturuldu)
        {
            throw new InvalidOperationException(
                "SIPARIS_TOPLAM: toplam yalniz olusturma asamasinda hesaplanir.");
        }

        TahminiToplam = kalemler.Sum(kalem => kalem.Tutar);
    }

    // Kapali gecis haritasi — gecersiz gecis state ve yan etki
    // birakmadan kararli SIPARIS_DURUM_GECIS hatasi firlatir.
    public void DurumDegistir(SiparisDurumu yeniDurum, DateTimeOffset simdi)
    {
        var gecerli = Gecisler.TryGetValue(Durum, out var hedefler) &&
            Array.Exists(hedefler, hedef => hedef == yeniDurum);
        if (!gecerli)
        {
            throw new InvalidOperationException(
                $"SIPARIS_DURUM_GECIS: {Durum} -> {yeniDurum} gecisi kapali kumede degil.");
        }

        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "SIPARIS_ZAMAN: gecis zamani olusturma zamanindan once olamaz.");
        }

        Durum = yeniDurum;
        GuncellemeZamani = utc;
        if (yeniDurum is SiparisDurumu.TeslimEdildi or SiparisDurumu.Basarisiz
            or SiparisDurumu.Iptal)
        {
            KapanisZamani = utc;
        }
    }

    private static string ZorunluAlan(string deger, int azamiUzunluk, string ad)
    {
        if (string.IsNullOrWhiteSpace(deger) || deger.Length > azamiUzunluk)
        {
            throw new ArgumentException($"{ad} 1-{azamiUzunluk} karakter olmalidir.", ad);
        }

        return deger;
    }
}
