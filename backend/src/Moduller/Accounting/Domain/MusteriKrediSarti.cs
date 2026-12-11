namespace TupBayiProje.Moduller.Accounting.Domain;

// SOT-ACC-001 / TBP-101: musterinin kredi limiti ve vade sarti — musteri
// basina tek kayitlik ayar (ledger degil; degisiklik yerinde guncellenir).
// Kredi limiti null = limitsiz, vade gunu null = vadesiz (pesin). Kredi
// asiminda ne yapilacagi Tenant Operations'in
// KrediLimitAsimiYoneticiOnayiZorunlu politikasina ve posting katmanina ait;
// bu kayit yalniz sinir degerlerini tasir ve degerlendirme kuralini verir.
public sealed class MusteriKrediSarti
{
    private MusteriKrediSarti(Guid isletmeId, Guid musteriId, decimal? krediLimiti, int? vadeGunu)
    {
        IsletmeId = isletmeId;
        MusteriId = musteriId;
        KrediLimiti = krediLimiti;
        VadeGunu = vadeGunu;
    }

    public Guid IsletmeId { get; private set; }

    // Customers'in musteri kimligine referans; fiziksel FK yalniz DDL'de
    // (modul sinirini asmamak icin EF iliskisi kurulmaz).
    public Guid MusteriId { get; private set; }

    // null = kredi limiti tanimli degil (limitsiz).
    public decimal? KrediLimiti { get; private set; }

    // null = vade tanimli degil (pesin); 0..3650 gun.
    public int? VadeGunu { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset GuncellemeZamani { get; private set; }

    public static MusteriKrediSarti Olustur(
        Guid isletmeId, Guid musteriId, decimal? krediLimiti, int? vadeGunu, DateTimeOffset simdi)
    {
        Dogrula(isletmeId, musteriId, krediLimiti, vadeGunu);
        var sart = new MusteriKrediSarti(isletmeId, musteriId, krediLimiti, vadeGunu);
        sart.OlusturmaZamani = simdi.ToUniversalTime();
        sart.GuncellemeZamani = sart.OlusturmaZamani;
        return sart;
    }

    public void Guncelle(decimal? krediLimiti, int? vadeGunu, DateTimeOffset simdi)
    {
        Dogrula(IsletmeId, MusteriId, krediLimiti, vadeGunu);
        KrediLimiti = krediLimiti;
        VadeGunu = vadeGunu;
        GuncellemeZamani = simdi.ToUniversalTime();
    }

    // Acik bakiye kredi limitiyle karsilastirilir; bakiyenin kendisi
    // cari_hareket defterinden turetilir (INV-FIN-001) — burada saklanmaz.
    public KrediDurumu KrediDurumunuDegerlendir(decimal acikBakiye)
    {
        if (KrediLimiti is null)
        {
            return KrediDurumu.LimitTanimliDegil;
        }

        return acikBakiye > KrediLimiti.Value
            ? KrediDurumu.LimitAsiminda
            : KrediDurumu.LimitDahilinde;
    }

    // Vade gunu verilen posting zamanina eklenerek vade tarihi uretilir;
    // vade tanimli degilse null doner (pesin kayit).
    public DateOnly? VadeTarihiHesapla(DateTimeOffset kayitZamani) =>
        VadeGunu is null
            ? null
            : DateOnly.FromDateTime(kayitZamani.UtcDateTime).AddDays(VadeGunu.Value);

    private static void Dogrula(Guid isletmeId, Guid musteriId, decimal? krediLimiti, int? vadeGunu)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (musteriId == Guid.Empty)
        {
            throw new ArgumentException("Musteri kimligi bos olamaz.", nameof(musteriId));
        }

        if (krediLimiti < 0)
        {
            throw new ArgumentException("Kredi limiti negatif olamaz.", nameof(krediLimiti));
        }

        if (krediLimiti is not null && decimal.Round(krediLimiti.Value, 4) != krediLimiti.Value)
        {
            throw new ArgumentException("Kredi limiti en fazla 4 ondalik hane tasiyabilir.", nameof(krediLimiti));
        }

        if (vadeGunu <= 0 || vadeGunu > 3650)
        {
            throw new ArgumentOutOfRangeException(nameof(vadeGunu), vadeGunu, "Vade gunu 1-3650 araliginda olmalidir.");
        }
    }
}
