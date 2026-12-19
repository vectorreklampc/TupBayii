namespace TupBayiProje.Moduller.Delivery.Domain;

// SOT-DEL-001 / sozlesme 2.3: teslimat aggregate'i — bir siparise
// aittir ve siparis basina tektir (ux_teslimat_siparis). Kapali gecis
// haritasi:
//
//   Planlandi -> Yuklendi -> Yolda -> TeslimEdildi
//                                   -> Basarisiz   (TeslimatiKapat)
//
// Deneme koleksiyonu (teslimat_denemesi) TBP-134 kurye akisiyla
// baglanir; bu aggregate o koleksiyonun ust kaydidir. gorev_id
// Orders `teslimat_gorev` kaydina mantiksal referanstir (modul
// sinirlari arasinda fiziksel FK kurulmaz — kurye_id emsali).
public sealed class Teslimat
{
    private static readonly Dictionary<TeslimatDurumu, TeslimatDurumu[]> Gecisler =
        new Dictionary<TeslimatDurumu, TeslimatDurumu[]>
        {
            [TeslimatDurumu.Planlandi] = [TeslimatDurumu.Yuklendi],
            [TeslimatDurumu.Yuklendi] = [TeslimatDurumu.Yolda],
            [TeslimatDurumu.Yolda] = [TeslimatDurumu.TeslimEdildi, TeslimatDurumu.Basarisiz],
            [TeslimatDurumu.TeslimEdildi] = [],
            [TeslimatDurumu.Basarisiz] = [],
        };

    private Teslimat(Guid id, Guid isletmeId, Guid siparisId, Guid gorevId)
    {
        Id = id;
        IsletmeId = isletmeId;
        SiparisId = siparisId;
        GorevId = gorevId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    // Orders `siparis` kaydina mantiksal referans — siparis basina tek
    // teslimat ux_teslimat_siparis ile zorlanir (retry ayni teslimat
    // altinda yeni deneme acar, sozlesme 2.3).
    public Guid SiparisId { get; private set; }

    // Orders `teslimat_gorev` kaydina mantiksal referans (FK'siz).
    public Guid GorevId { get; private set; }

    public TeslimatDurumu Durum { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    // Terminal duruma giris zamani (TeslimEdildi | Basarisiz).
    public DateTimeOffset? KapanisZamani { get; private set; }

    public static Teslimat PlanlandiOlustur(
        Guid isletmeId, Guid siparisId, Guid gorevId, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (siparisId == Guid.Empty)
        {
            throw new ArgumentException("Siparis kimligi bos olamaz.", nameof(siparisId));
        }

        if (gorevId == Guid.Empty)
        {
            throw new ArgumentException("Gorev kimligi bos olamaz.", nameof(gorevId));
        }

        return new Teslimat(Guid.CreateVersion7(), isletmeId, siparisId, gorevId)
        {
            Durum = TeslimatDurumu.Planlandi,
            OlusturmaZamani = simdi.ToUniversalTime(),
            GuncellemeZamani = simdi.ToUniversalTime(),
        };
    }

    // Kapali gecis haritasi — gecersiz gecis state ve yan etki
    // birakmadan kararli TESLIMAT_DURUM hatasi firlatir; gecis zamani
    // olusturmadan once olamaz (Siparis.DurumDegistir kalibi).
    public void DurumDegistir(TeslimatDurumu yeniDurum, DateTimeOffset simdi)
    {
        var utc = simdi.ToUniversalTime();
        if (utc < OlusturmaZamani)
        {
            throw new ArgumentOutOfRangeException(
                nameof(simdi),
                "TESLIMAT_ZAMAN: gecis zamani olusturma zamanindan once olamaz.");
        }

        var gecerli = Gecisler.TryGetValue(Durum, out var hedefler) &&
            Array.Exists(hedefler, hedef => hedef == yeniDurum);
        if (!gecerli)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {Durum} -> {yeniDurum} gecisi kapali kumede degil.");
        }

        Durum = yeniDurum;
        GuncellemeZamani = utc;
        if (yeniDurum is TeslimatDurumu.TeslimEdildi or TeslimatDurumu.Basarisiz)
        {
            KapanisZamani = utc;
        }
    }
}
