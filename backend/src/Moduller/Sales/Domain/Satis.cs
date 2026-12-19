namespace TupBayiProje.Moduller.Sales.Domain;

// SOT-SAL-001 / Satis-POS sozlesmesi 2: satis aggregate'i — baslik +
// kalem satirlari + odeme satirlari + kapali durum kumesi. Her satis
// Taslak olarak dogar ve yalniz Taslak -> Tamamlandi -> (Iptal | Ters)
// gecisleriyle ilerler; hard-delete yoktur (SOT-SAL-002).
// genel_toplam = urun ara toplami - indirim + depozito toplami
// (Figma 7:609 Tutar Ozeti; TBP-122: depozito net adet uzerinden;
// TBP-124: indirim yalniz urun ara toplami kadar olabilir — depozito
// indirilemez). Odeme toplami tamamlanmada genel toplama esittir.
public sealed class Satis
{
    public const int BelgeNoAzamiUzunlugu = 16;

    public const int IndirimGerekcesiAzamiUzunlugu = 200;

    public const int IdempotencyAnahtariAzamiUzunlugu = 128;

    public const int IstekOzetiAzamiUzunlugu = 64;

    private readonly List<SatisKalemi> kalemler = [];

    private readonly List<SatisOdeme> odemeler = [];

    private Satis(Guid id, Guid isletmeId, Guid? musteriId)
    {
        Id = id;
        IsletmeId = isletmeId;
        MusteriId = musteriId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Cari odeme satiri varsa zorunludur (borclandirma musteriye
    // baglanir); pesin satislarda bos kalabilir.
    public Guid? MusteriId { get; private set; }

    // SAT-YYYY-NNNNNN; yalniz BelgeNumaraUretici'nden gelir ve
    // Tamamlandi'da zorunludur.
    public string? BelgeNo { get; private set; }

    public SatisDurumu Durum { get; private set; }

    public decimal GenelToplam { get; private set; }

    // Satis-duzeyi indirim (Figma 7:609'da ayri ozet satiri);
    // yalniz urun ara toplamini asamaz — depozito indirilemez.
    public decimal IndirimTutari { get; private set; }

    // Indirim > 0 ise zorunludur; tamamlanmis satista dondurulur.
    public string? IndirimGerekcesi { get; private set; }

    // Fiyat override/indirim icin onaylayan yoneticinin kullanici
    // kimligi snapshot'i — Identity'ye FK'siz referans (SOT-OPS-003
    // kalibi); rol dogrulamasi TBP-78 rol modeli gelene dek cagiranin
    // sorumlulugundadir, kayit bu beyani belgeler.
    public Guid? FiyatOnayKullaniciId { get; private set; }

    // Intent'ten gelen anahtar — retry katmani uretmez. Ayni anahtar +
    // ayni istek ozeti tek mantiksal sonuc; farkli ozet kararli
    // conflict uretir (INV-FIN-004).
    public string IdempotencyAnahtari { get; private set; } = string.Empty;

    // Tamamlama isteginin normalize ozeti (SHA-256 hex) — replay'de
    // payload esitligi bununla kanitlanir.
    public string IstekOzeti { get; private set; } = string.Empty;

    // Reversal kaydinin baglandigi orijinal satis (SOT-SAL-002;
    // reversal akisi TBP-125).
    public Guid? TersSatisId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset? TamamlanmaZamani { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public DateTimeOffset? TersZamani { get; private set; }

    public IReadOnlyCollection<SatisKalemi> Kalemler => kalemler;

    public IReadOnlyCollection<SatisOdeme> Odemeler => odemeler;

    // Yetki kuralinin kapsami: satis-duzeyi indirim veya herhangi bir
    // kalemede fiyat override — isletme ayari acikken onay zorunludur.
    public bool FiyatYetkiGerekliMi =>
        IndirimTutari > 0 || kalemler.Any(kalem => kalem.FiyatOverrideMi);

    public static Satis TaslakOlustur(
        Guid isletmeId,
        Guid? musteriId,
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
            throw new ArgumentException(
                "Musteri kimligi bos guid olamaz.", nameof(musteriId));
        }

        var satis = new Satis(Guid.CreateVersion7(), isletmeId, musteriId)
        {
            IdempotencyAnahtari = MetinZorla(
                idempotencyAnahtari, IdempotencyAnahtariAzamiUzunlugu, nameof(idempotencyAnahtari)),
            IstekOzeti = MetinZorla(istekOzeti, IstekOzetiAzamiUzunlugu, nameof(istekOzeti)),
            Durum = SatisDurumu.Taslak,
            OlusturmaZamani = simdi.ToUniversalTime(),
        };
        return satis;
    }

    public SatisKalemi KalemEkle(
        Guid tupTuruId,
        int miktar,
        int bosIadeMiktari,
        decimal birimFiyat,
        decimal depozitoBirimTutari,
        Guid? iadeTupTuruId = null,
        decimal? listeBirimFiyati = null)
    {
        DurumZorla(SatisDurumu.Taslak);
        var kalem = new SatisKalemi(
            Id,
            IsletmeId,
            kalemler.Count + 1,
            tupTuruId,
            miktar,
            bosIadeMiktari,
            birimFiyat,
            depozitoBirimTutari,
            iadeTupTuruId,
            listeBirimFiyati);
        kalemler.Add(kalem);
        GenelToplamYenidenHesapla();
        return kalem;
    }

    // Satis-duzeyi indirim yazar — yalniz Taslak'ta; pozitif indirim
    // gerekce ister ve urun ara toplamini (kalem tutarlari) asamaz:
    // depozito bir yukumluluk oldugundan indirilemez. 0 yazmak
    // indirimi ve gerekcesini siler.
    public void IndirimYaz(decimal tutar, string? gerekce)
    {
        DurumZorla(SatisDurumu.Taslak);
        if (tutar < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), "Indirim tutari negatif olamaz.");
        }

        var normal = (gerekce ?? string.Empty).Trim();
        if (tutar > 0)
        {
            if (normal.Length is 0 || normal.Length > IndirimGerekcesiAzamiUzunlugu)
            {
                throw new ArgumentException(
                    $"Indirim gerekcesi 1-{IndirimGerekcesiAzamiUzunlugu} karakter olmalidir.",
                    nameof(gerekce));
            }

            if (tutar > kalemler.Sum(kalem => kalem.Tutar))
            {
                throw new InvalidOperationException(
                    "SATIS_INDIRIM: indirim urun ara toplamini asamaz (depozito indirilemez).");
            }
        }

        IndirimTutari = tutar;
        IndirimGerekcesi = tutar > 0 ? normal : null;
        GenelToplamYenidenHesapla();
    }

    // Yonetici onayini snapshot olarak yazar — yalniz Taslak'ta.
    // Onay veren kimligin rol/yetki dogrulamasi TBP-78 rol modeline
    // defer'dir; bu kayit beyani ve anligi belgeler.
    public void FiyatOnayiYaz(Guid kullaniciId)
    {
        DurumZorla(SatisDurumu.Taslak);
        if (kullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "Onaylayan kullanici kimligi bos olamaz.", nameof(kullaniciId));
        }

        FiyatOnayKullaniciId = kullaniciId;
    }

    public SatisOdeme OdemeEkle(OdemeTuru turu, decimal tutar)
    {
        DurumZorla(SatisDurumu.Taslak);
        var odeme = new SatisOdeme(Id, IsletmeId, odemeler.Count + 1, turu, tutar);
        odemeler.Add(odeme);
        return odeme;
    }

    // SOT-CYL-002 / sozlesme 2.5: SOT-CYL-002 evaluation kararini
    // verilen satira yazar — yalniz Taslak'ta. Capraz-tur iade
    // varsa her iade kaleminde karar snapshot'i tamamlanmadan once
    // zorunludur (Tamamla kapisi da zorlar).
    public void DegisimKarariYaz(
        int kalemSira, string iadeMarka, decimal iadeKapasiteKg, DegisimIzinSonucu sonucu)
    {
        DurumZorla(SatisDurumu.Taslak);
        var kalem = kalemler.SingleOrDefault(aday => aday.Sira == kalemSira)
            ?? throw new ArgumentException(
                $"Sira {kalemSira} ile satis kalemi bulunamadi.", nameof(kalemSira));
        kalem.DegisimKarariYaz(iadeMarka, iadeKapasiteKg, sonucu);
    }

    // Taslak -> Tamamlandi. Stok hareketleri ve belge numarasi ayni
    // transaction'da servis tarafindan yazilir; burasi yalniz aggregate
    // kurallarini zorlar. tersSatisId verilirse bu kayit bir reversal
    // belgesidir ve orijinalini isaretler (sozlesme 3).
    public void Tamamla(string belgeNo, DateTimeOffset simdi, Guid? tersSatisId = null)
    {
        DurumZorla(SatisDurumu.Taslak);
        if (kalemler.Count == 0)
        {
            throw new InvalidOperationException("SATIS_KALEM: satis en az bir kalem icerir.");
        }

        if (odemeler.Count == 0)
        {
            throw new InvalidOperationException("SATIS_ODEME: satis en az bir odeme satiri icerir.");
        }

        if (odemeler.Sum(odeme => odeme.Tutar) != GenelToplam)
        {
            throw new InvalidOperationException(
                "SATIS_ODEME: odeme toplami genel toplama esit olmalidir (Kalan=0).");
        }

        if (odemeler.Any(odeme => odeme.Turu == OdemeTuru.Cari) && !MusteriId.HasValue)
        {
            throw new InvalidOperationException(
                "SATIS_CARI: cari odeme satiri musteri baglantisi gerektirir.");
        }

        // Depozito yukumlulugu musteri emanetine baglanir (SOT-CYL-003);
        // musteri baglantisi olmadan takip edilemez — fail-closed.
        if (kalemler.Any(kalem => kalem.DepozitoBirimTutari > 0) && !MusteriId.HasValue)
        {
            throw new InvalidOperationException(
                "SATIS_DEPOZITO: depozito kalemi musteri baglantisi gerektirir.");
        }

        // Bos iade tasiyan her kalemde degisim degerlendirme karari
        // snapshot'i zorunludur — degerlendirmesiz iade tamamlanamaz
        // (sozlesme 2.5 karar-ani kurali).
        if (kalemler.Any(kalem => kalem.BosIadeMiktari > 0 && kalem.DegisimSonucu is null))
        {
            throw new InvalidOperationException(
                "SATIS_DEGISIM: bos iade kalemi degisim degerlendirme karari gerektirir.");
        }

        // Yetki kuralinin ayar okumasi servisin tx'inde yapilir;
        // burada yazilmis bir onay kaydi varken kapsam disinda da
        // saklanabilir — red yalniz ayar acik + onaysiz durumdadir.
        BelgeNo = MetinZorla(belgeNo, BelgeNoAzamiUzunlugu, nameof(belgeNo));
        if (tersSatisId.HasValue)
        {
            if (tersSatisId.Value == Guid.Empty || tersSatisId.Value == Id)
            {
                throw new ArgumentException(
                    "Ters satis kimligi gecersiz.", nameof(tersSatisId));
            }

            // Reversal kaydi orijinalini gecis aninda isaretler —
            // Taslak satirinda ters_satis_id null sarti (ck_satis_zamanlar)
            // bunu gecisle birlikte yazmayi zorunlu kilar.
            TersSatisId = tersSatisId.Value;
        }

        TamamlanmaZamani = simdi.ToUniversalTime();
        Durum = SatisDurumu.Tamamlandi;
    }

    // Taslak|Ters -> Iptal yasak degildir ancak bu aggregate'de iptal
    // yalniz Taslak (taslak silme) veya Tamamlandi (sozlesme 3 iptal
    // akisi — ters etkiler servisin tx'inde yazilir) durumundan yapilir;
    // Ters zaten terminaldir.
    public void IptalEt(DateTimeOffset simdi)
    {
        if (Durum is not (SatisDurumu.Taslak or SatisDurumu.Tamamlandi))
        {
            throw new InvalidOperationException(
                $"SATIS_DURUM: islem Taslak veya Tamamlandi durumu gerektirir, {Durum} durumunda.");
        }

        IptalZamani = simdi.ToUniversalTime();
        Durum = SatisDurumu.Iptal;
    }

    // Reversal iliskisini kurar — orijinal satis Tamamlandi'dan Ters'e
    // gecer ve reversal kaydina isaret eder (sozlesme 3; ters
    // hareketler ayni transaction'da servis tarafindan yazilir).
    public void TersBagla(Guid tersSatisId, DateTimeOffset simdi)
    {
        DurumZorla(SatisDurumu.Tamamlandi);
        if (tersSatisId == Guid.Empty || tersSatisId == Id)
        {
            throw new ArgumentException(
                "Ters satis kimligi gecersiz.", nameof(tersSatisId));
        }

        TersSatisId = tersSatisId;
        TersZamani = simdi.ToUniversalTime();
        Durum = SatisDurumu.Ters;
    }

    private void DurumZorla(SatisDurumu beklenen)
    {
        if (Durum != beklenen)
        {
            throw new InvalidOperationException(
                $"SATIS_DURUM: islem {beklenen} durumu gerektirir, {Durum} durumunda.");
        }
    }

    private void GenelToplamYenidenHesapla()
    {
        GenelToplam =
            kalemler.Sum(kalem => kalem.Tutar + kalem.DepozitoTutari) - IndirimTutari;
    }

    private static string MetinZorla(string deger, int azamiUzunluk, string parametreAdi)
    {
        var normal = (deger ?? string.Empty).Trim();
        if (normal.Length is 0 || normal.Length > azamiUzunluk)
        {
            throw new ArgumentException(
                $"Metin 1-{azamiUzunluk} karakter olmalidir.", parametreAdi);
        }

        return normal;
    }
}
