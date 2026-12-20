namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-002 / TBP-147 (sozlesme §2.6): (kasa, is_gunu) basina tek gun
// sonu mutabakat kaydi. Sayim aninda beklenen tutar defter-turetimli
// snapshot'lanir ve write-once'tur; fark = sayilan - beklenen.
// Durum makinesi: Acik -> Kapali (fark sifir veya onay politika
// gerektirmiyorsa GunKapat) ya da Acik -> FarkOnayiBekliyor -> Kapali
// (fark != 0 ve onay zorunlu). Fark onayi sayimi yapandan bagimsiz
// yetki ister — ayni kullanici FarkOnayla cagiramaz (§4).
public sealed class GunSonu
{
    private GunSonu(
        Guid id, Guid isletmeId, Guid kasaId, DateOnly isGunu,
        decimal sayilanTutar, decimal beklenenTutar,
        Guid sayimYapanKullaniciId, GunSonuDurumu durum)
    {
        Id = id;
        IsletmeId = isletmeId;
        KasaId = kasaId;
        IsGunu = isGunu;
        SayilanTutar = sayilanTutar;
        BeklenenTutar = beklenenTutar;
        Fark = sayilanTutar - beklenenTutar;
        SayimYapanKullaniciId = sayimYapanKullaniciId;
        Durum = durum;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid KasaId { get; private set; }

    public DateOnly IsGunu { get; private set; }

    // Fiziksel sayim sonucu — write-once; kapali gun sayimi degismez,
    // duzeltme §3 correction yoluna aittir.
    public decimal SayilanTutar { get; private set; }

    // Sayim aninda kasa_hareket defterinden turetilen beklenen fiziksel
    // nakit — write-once snapshot (§2.6 adim 1).
    public decimal BeklenenTutar { get; private set; }

    // SayilanTutar - BeklenenTutar; negatif kasa eksigi, pozitif fazla.
    public decimal Fark { get; private set; }

    public GunSonuDurumu Durum { get; private set; }

    public Guid SayimYapanKullaniciId { get; private set; }

    public Guid? FarkOnayKullaniciId { get; private set; }

    public DateTimeOffset? FarkOnayZamani { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    // farkOnayiZorunlu: isletme_operasyon_ayarlari.gun_sonu_fark_onayi_zorunlu
    // — fark != 0 ve zorunluysa kayit FarkOnayiBekliyor acilir, aksi
    // halde Acik (GunKapat tek adimda kapatabilir).
    public static GunSonu SayimKaydiOlustur(
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        decimal sayilanTutar,
        decimal beklenenTutar,
        Guid sayimYapanKullaniciId,
        bool farkOnayiZorunlu,
        DateTimeOffset simdi)
    {
        if (sayilanTutar < 0)
        {
            throw new ArgumentException(
                "SAYIM_GECERSIZ: sayilan tutar negatif olamaz.", nameof(sayilanTutar));
        }

        if (sayimYapanKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "SAYIM_KULLANICI: sayim yapan kullanici kimligi bos olamaz.",
                nameof(sayimYapanKullaniciId));
        }

        var durum = sayilanTutar - beklenenTutar != 0 && farkOnayiZorunlu
            ? GunSonuDurumu.FarkOnayiBekliyor
            : GunSonuDurumu.Acik;
        return new GunSonu(
            Guid.CreateVersion7(), isletmeId, kasaId, isGunu, sayilanTutar,
            beklenenTutar, sayimYapanKullaniciId, durum)
        {
            OlusturmaZamani = simdi,
        };
    }

    // FarkOnayiBekliyor -> Kapali. §4: onay sayimi yapandan farkli
    // operasyon/yonetici yetkisi ister; durum bariyerini gecmis cagri
    // replay'dir (durum Kapali iken bu metot cagrilmaz).
    public void FarkiOnayla(Guid onaylayanKullaniciId, DateTimeOffset simdi)
    {
        if (Durum != GunSonuDurumu.FarkOnayiBekliyor)
        {
            throw new InvalidOperationException(
                $"GUN_SONU_DURUM: fark onayi yalniz FarkOnayiBekliyor durumunda yapilir " +
                $"(currentState={Durum}).");
        }

        if (onaylayanKullaniciId == SayimYapanKullaniciId)
        {
            throw new InvalidOperationException(
                "FARK_ONAY_YETKI: fark onayi sayimi yapandan farkli kullanici gerektirir.");
        }

        if (onaylayanKullaniciId == Guid.Empty)
        {
            throw new InvalidOperationException(
                "FARK_ONAY_YETKI: onaylayan kullanici kimligi bos olamaz.");
        }

        FarkOnayKullaniciId = onaylayanKullaniciId;
        FarkOnayZamani = simdi;
        Durum = GunSonuDurumu.Kapali;
    }

    // Acik -> Kapali (GunKapat: fark sifir veya politika onay istemiyor).
    public void Kapat()
    {
        if (Durum != GunSonuDurumu.Acik)
        {
            throw new InvalidOperationException(
                $"GUN_SONU_DURUM: kapanis yalniz Acik kayittan yapilir; " +
                $"FarkOnayiBekliyor icin FarkiOnayla gerekir (currentState={Durum}).");
        }

        Durum = GunSonuDurumu.Kapali;
    }
}
