namespace TupBayiProje.Moduller.Notifications.Domain;

// SOT-NOT-001 / sozlesme 5.2: bildirim aggregate'i — teslim durumu ve
// kullanici aksiyon durumu tek kayitta tasir. Dedup anahtari
// (kaynak_olay_id, alici_kimligi, kanal) DB'de ux_bildirim_dedup ile
// zorlanir; ayni olayin tekrar tuketimi ikinci kayit uretmez.
//
// Teslim gecis haritasi:
//   Planlandi -> Gonderiliyor -> Iletildi
//             -> Susturuldu (tercih; bu dilimde uretici yok)
//   Gonderiliyor -> Iletildi | Karantina
//
// Kullanici gecisleri:
//   Okunmadi -> Okundu | AksiyonAlindi
//
// Durum gecmisi her kenarda bildirim_durum_gecmisi'ne yazilir; bu kayit
// audit degil gecici durum izidir (QUESTION kaydi 2026-12-26).
public sealed class Bildirim
{
    public const string HataKoduDurumGecersiz = "BILDIRIM_DURUM_GECERSIZ";

    private readonly List<BildirimDurumGecmisi> gecmis = [];

    private static readonly Dictionary<BildirimDurumu, BildirimDurumu[]> TeslimGecisleri =
        new Dictionary<BildirimDurumu, BildirimDurumu[]>
        {
            [BildirimDurumu.Planlandi] = [BildirimDurumu.Gonderiliyor, BildirimDurumu.Susturuldu],
            [BildirimDurumu.Gonderiliyor] = [BildirimDurumu.Iletildi, BildirimDurumu.Karantina],
            [BildirimDurumu.Iletildi] = [],
            [BildirimDurumu.Susturuldu] = [],
            [BildirimDurumu.Karantina] = [],
        };

    private Bildirim(Guid id, Guid isletmeId, Guid aliciKimligi, string kanal, Guid kaynakOlayId)
    {
        Id = id;
        IsletmeId = isletmeId;
        AliciKimligi = aliciKimligi;
        Kanal = kanal;
        KaynakOlayId = kaynakOlayId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Ilk dilimde isletme bazinda kayit: alici kimligi isletmenin
    // kimligidir (kullanici karari, 2026-12-26).
    public Guid AliciKimligi { get; private set; }

    public string Kanal { get; private set; } = string.Empty;

    // Ureten olayin message_id'si; kanala idempotency-key olarak da iletilir.
    public Guid KaynakOlayId { get; private set; }

    public string OlayAdi { get; private set; } = string.Empty;

    public string Baslik { get; private set; } = string.Empty;

    public string Govde { get; private set; } = string.Empty;

    // Istemci tarafindaki aksiyon hedefi (route); kaynak domain state'ini
    // degistirmez, yalniz ilgili ekrani isaret eder.
    public string Hedef { get; private set; } = string.Empty;

    public BildirimDurumu Durum { get; private set; }

    public BildirimKullaniciDurumu KullaniciDurumu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public IReadOnlyList<BildirimDurumGecmisi> Gecmis => gecmis;

    public static Bildirim PlanlandiOlustur(
        Guid isletmeId,
        Guid aliciKimligi,
        string kanal,
        Guid kaynakOlayId,
        string olayAdi,
        BildirimIcerigi icerik,
        DateTimeOffset simdi)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kanal);
        ArgumentException.ThrowIfNullOrWhiteSpace(olayAdi);
        ArgumentNullException.ThrowIfNull(icerik);
        if (isletmeId == Guid.Empty || aliciKimligi == Guid.Empty || kaynakOlayId == Guid.Empty)
        {
            throw new ArgumentException("Bildirim kimlikleri bos olamaz.");
        }

        var bildirim = new Bildirim(Guid.CreateVersion7(), isletmeId, aliciKimligi, kanal, kaynakOlayId)
        {
            OlayAdi = olayAdi,
            Baslik = icerik.Baslik,
            Govde = icerik.Govde,
            Hedef = icerik.Hedef,
            Durum = BildirimDurumu.Planlandi,
            KullaniciDurumu = BildirimKullaniciDurumu.Okunmadi,
            OlusturmaZamani = simdi,
            GuncellemeZamani = simdi,
        };
        return bildirim;
    }

    public void GonderimeBasla(DateTimeOffset simdi) => TeslimGecisi(BildirimDurumu.Gonderiliyor, simdi);

    public void IletildiIsaretle(DateTimeOffset simdi) => TeslimGecisi(BildirimDurumu.Iletildi, simdi);

    public void KarantinayaAt(DateTimeOffset simdi) => TeslimGecisi(BildirimDurumu.Karantina, simdi);

    // Kullanici aksiyonlari yalniz iletilen bildirimde anlamlidir.
    public void OkunduIsaretle(DateTimeOffset simdi)
    {
        IletildiGerektir();
        if (KullaniciDurumu is not BildirimKullaniciDurumu.Okunmadi)
        {
            throw new InvalidOperationException(
                $"{HataKoduDurumGecersiz}: {KullaniciDurumu} durumundaki bildirim " +
                $"Okundu isaretlenemez (currentState={KullaniciDurumu}).");
        }

        KullaniciGecisi(BildirimKullaniciDurumu.Okundu, simdi);
    }

    public void AksiyonAl(DateTimeOffset simdi)
    {
        IletildiGerektir();
        if (KullaniciDurumu is not BildirimKullaniciDurumu.Okunmadi)
        {
            throw new InvalidOperationException(
                $"{HataKoduDurumGecersiz}: {KullaniciDurumu} durumundaki bildirime " +
                $"aksiyon uygulanamaz (currentState={KullaniciDurumu}).");
        }

        KullaniciGecisi(BildirimKullaniciDurumu.AksiyonAlindi, simdi);
    }

    private void TeslimGecisi(BildirimDurumu hedef, DateTimeOffset simdi)
    {
        if (!TeslimGecisleri[Durum].Contains(hedef))
        {
            throw new InvalidOperationException(
                $"{HataKoduDurumGecersiz}: teslim durumu {Durum} -> {hedef} " +
                $"gecersiz (currentState={Durum}).");
        }

        GecisKaydet("durum", Durum.ToString(), hedef.ToString(), simdi);
        Durum = hedef;
        GuncellemeZamani = simdi;
    }

    private void KullaniciGecisi(BildirimKullaniciDurumu hedef, DateTimeOffset simdi)
    {
        GecisKaydet("kullanici_durumu", KullaniciDurumu.ToString(), hedef.ToString(), simdi);
        KullaniciDurumu = hedef;
        GuncellemeZamani = simdi;
    }

    private void IletildiGerektir()
    {
        if (Durum is not BildirimDurumu.Iletildi)
        {
            throw new InvalidOperationException(
                $"{HataKoduDurumGecersiz}: teslim durumu {Durum} olan bildirimde " +
                $"kullanici aksiyonu yapilamaz (currentState={Durum}).");
        }
    }

    private void GecisKaydet(string alan, string onceki, string sonraki, DateTimeOffset simdi) =>
        gecmis.Add(BildirimDurumGecmisi.Olustur(Id, alan, onceki, sonraki, simdi));
}
