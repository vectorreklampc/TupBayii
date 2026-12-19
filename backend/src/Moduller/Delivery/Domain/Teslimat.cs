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
    private readonly List<TeslimatDenemesi> denemeler = [];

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

    // Arac-iade kapanis zamani (TBP-138) — durum kumesinden ayri
    // write-once reconcile kaydi.
    public DateTimeOffset? IadeKapanisZamani { get; private set; }

    // Deneme koleksiyonu (SOT-DEL-001: teslimat denemeleri bu
    // aggregate'in alt kaydidir). Disaridan degistirilemez; yeni deneme
    // DenemeAc ile acilir.
    public IReadOnlyList<TeslimatDenemesi> Denemeler => denemeler;

    // Yeni deneme acar — teslimat terminaldeyse reddedilir (sozlesme
    // 2.3: terminal teslimatta retry yoktur) ve ayni anda en fazla bir
    // Acik|Yolda denemesi olabilir (ux_deneme_teslimat_aktif cift
    // katman). Sira mevcut denemelerin en buyugunden bir fazlasidir;
    // ilk cagrida 1 verir.
    public TeslimatDenemesi DenemeAc(DateTimeOffset simdi)
    {
        if (Durum is TeslimatDurumu.TeslimEdildi or TeslimatDurumu.Basarisiz)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {Durum} durumundaki teslimatta yeni deneme " +
                "acilamaz (currentState=" + Durum + ").");
        }

        var aktif = denemeler.Any(
            d => d.Durum is DenemeDurumu.Acik or DenemeDurumu.Yolda);
        if (aktif)
        {
            throw new InvalidOperationException(
                "DENEME_AKTIF: teslimatta zaten acik bir deneme var — " +
                "yeni deneme ancak onceki deneme terminal kapaninca acilir.");
        }

        var sira = denemeler.Count == 0 ? 1 : denemeler.Max(d => d.Sira) + 1;
        var deneme = TeslimatDenemesi.AcikOlustur(IsletmeId, Id, sira, simdi);
        denemeler.Add(deneme);
        return deneme;
    }

    // Aktif (Acik|Yolda) denemeyi dondurur; yoksa null.
    public TeslimatDenemesi? AktifDeneme() =>
        denemeler.FirstOrDefault(
            d => d.Durum is DenemeDurumu.Acik or DenemeDurumu.Yolda);

    // Gorev iptali sonrasi yeniden-dispatch baglamasi (TBP-137 /
    // sozlesme 2.3 reconcile): terminal olmayan teslimat yeni goreve
    // baglanir — deneme kayitlari ve durum korunur, boylece iptal
    // edilen gorevin teslimati yeni gorev uzerinden YolaCik/TeslimEt
    // akisina devam edebilir. Terminal teslimatta bag degismez.
    public void GoreveYenidenBagla(Guid yeniGorevId)
    {
        if (yeniGorevId == Guid.Empty)
        {
            throw new ArgumentException("Gorev kimligi bos olamaz.", nameof(yeniGorevId));
        }

        if (Durum is TeslimatDurumu.TeslimEdildi or TeslimatDurumu.Basarisiz)
        {
            throw new InvalidOperationException(
                $"TESLIMAT_DURUM: {Durum} durumundaki teslimat yeni goreve " +
                "baglanamaz (currentState=" + Durum + ").");
        }

        GorevId = yeniGorevId;
    }

    // TBP-138 / sozlesme 2.5: arac-turu donus kapanis kaydi — write-once
    // bayrak; durum kumesine dokunmaz (iade kapanisi teslimat yasam
    // dongusunden ayri bir reconcile kaynagidir: terminal teslimatta
    // da, gorev iptaliyle acik kalan teslimatta da yazilabilir).
    // Ikinci cagri replay olarak no-op okunur.
    public void IadeyiKapat(DateTimeOffset simdi)
    {
        if (IadeKapanisZamani is not null)
        {
            return;
        }

        IadeKapanisZamani = simdi.ToUniversalTime();
        GuncellemeZamani = simdi.ToUniversalTime();
    }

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
