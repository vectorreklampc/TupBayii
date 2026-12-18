namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-002 / INV-STK-001/004: fiziksel stok degisikliginin tek
// authoritative kaydi. Append-only'dir — UPDATE/DELETE veri katmaninda
// engellidir; duzeltme bagli ters kayitla (TersKayitId) yapilir.
// HareketTuru degeri Cylinders'in canonical sozlugundendir (SOT-CYL-001);
// Domain katmani modul disi sozluge baglanamadigindan bu alan varchar
// tasir — kapali kume kontrolu yazma sinirindaki
// Altyapi.StokHareketYazici'da enum parametresiyle zorlanir.
// Kaynak ve hedef taraflar kendi stok durumunu tasir (INV-STK-002):
// ornegin bos alimi musterinin dolu emanetinden duser, araca bos yazar.
public sealed class StokHareket
{
    public const int HareketTuruAzamiUzunlugu = 40;

    public const int HareketAnahtariAzamiUzunlugu = 64;

    private StokHareket(
        Guid id,
        Guid isletmeId,
        Guid tupTuruId,
        string hareketTuru,
        Guid? kaynakLokasyonId,
        StokDurumu? kaynakDurumu,
        Guid? hedefLokasyonId,
        StokDurumu? hedefDurumu,
        int miktar,
        string hareketAnahtari,
        Guid? tersKayitId)
    {
        Id = id;
        IsletmeId = isletmeId;
        TupTuruId = tupTuruId;
        HareketTuru = hareketTuru;
        KaynakLokasyonId = kaynakLokasyonId;
        KaynakDurumu = kaynakDurumu;
        HedefLokasyonId = hedefLokasyonId;
        HedefDurumu = hedefDurumu;
        Miktar = miktar;
        HareketAnahtari = hareketAnahtari;
        TersKayitId = tersKayitId;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid TupTuruId { get; private set; }

    public string HareketTuru { get; private set; }

    // Dis kaynakli hareketlerde (tedarik kabul) null; lokasyon ic dis
    // referansi icin tup.stok_lokasyon'a bilesik FK tasir.
    public Guid? KaynakLokasyonId { get; private set; }

    // Kaynak lokasyonunun dusulecek bakiye durumu (Dolu/Bos).
    public StokDurumu? KaynakDurumu { get; private set; }

    // Disa giden hareketlerde (tedarik iade) null.
    public Guid? HedefLokasyonId { get; private set; }

    // Hedef lokasyonuna yazilacak bakiye durumu (Dolu/Bos).
    public StokDurumu? HedefDurumu { get; private set; }

    public int Miktar { get; private set; }

    // Intent'ten gelen idempotency anahtari; isletme bazinda tekil.
    public string HareketAnahtari { get; private set; }

    // INV-STK-004: bu kayit baska bir hareketin ters kaydiysa orijinalin
    // kimligi; DB'de kismi unique indeks tek reversal zorlar.
    public Guid? TersKayitId { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public static StokHareket Olustur(
        Guid isletmeId,
        Guid tupTuruId,
        string hareketTuru,
        Guid? kaynakLokasyonId,
        StokDurumu? kaynakDurumu,
        Guid? hedefLokasyonId,
        StokDurumu? hedefDurumu,
        int miktar,
        string hareketAnahtari,
        Guid? tersKayitId,
        DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (tupTuruId == Guid.Empty)
        {
            throw new ArgumentException("Tup turu kimligi bos olamaz.", nameof(tupTuruId));
        }

        if (!kaynakLokasyonId.HasValue && !hedefLokasyonId.HasValue)
        {
            throw new ArgumentException(
                "Hareket en az bir lokasyon tasimalidir.", nameof(kaynakLokasyonId));
        }

        if (kaynakLokasyonId == Guid.Empty || hedefLokasyonId == Guid.Empty
            || (kaynakLokasyonId.HasValue && kaynakLokasyonId == hedefLokasyonId))
        {
            throw new ArgumentException(
                "Kaynak ve hedef lokasyonlari gecerli ve farkli olmalidir.",
                nameof(kaynakLokasyonId));
        }

        DurumUygunlugunuDogrula(kaynakLokasyonId, kaynakDurumu, nameof(kaynakDurumu));
        DurumUygunlugunuDogrula(hedefLokasyonId, hedefDurumu, nameof(hedefDurumu));

        if (miktar <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(miktar), "Miktar pozitif olmalidir.");
        }

        if (tersKayitId == Guid.Empty)
        {
            throw new ArgumentException("Ters kayit kimligi bos olamaz.", nameof(tersKayitId));
        }

        var hareket = new StokHareket(
            Guid.CreateVersion7(),
            isletmeId,
            tupTuruId,
            MetinDogrula(hareketTuru, HareketTuruAzamiUzunlugu, nameof(hareketTuru)),
            kaynakLokasyonId,
            kaynakDurumu,
            hedefLokasyonId,
            hedefDurumu,
            miktar,
            MetinDogrula(hareketAnahtari, HareketAnahtariAzamiUzunlugu, nameof(hareketAnahtari)),
            tersKayitId);
        hareket.OlusturmaZamani = simdi.ToUniversalTime();
        return hareket;
    }

    // Durum ancak taraf lokasyonuyla birlikte gelir; ikisi birlikte null
    // veya birlikte dolu olmak zorundadir.
    private static void DurumUygunlugunuDogrula(
        Guid? lokasyonId, StokDurumu? durum, string parametre)
    {
        if (lokasyonId.HasValue != durum.HasValue)
        {
            throw new ArgumentException(
                "Lokasyon ve durumu birlikte dolu veya birlikte bos olmalidir.", parametre);
        }

        if (durum.HasValue && !Enum.IsDefined(durum.Value))
        {
            throw new ArgumentOutOfRangeException(parametre, "Bilinmeyen stok durumu.");
        }
    }

    private static string MetinDogrula(string deger, int azami, string parametre)
    {
        ArgumentNullException.ThrowIfNull(deger);

        var normal = deger.Trim();
        if (normal.Length is 0 || normal.Length > azami)
        {
            throw new ArgumentException($"Deger 1-{azami} karakter olmalidir.", parametre);
        }

        return normal;
    }
}
