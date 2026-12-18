namespace TupBayiProje.Moduller.Inventory.Domain;

// SOT-INV-004: fiziksel sayim tutanagi — lokasyon bazinda sistem
// bakiyesiyle karsilastirilan sayim kaydi. Stok dogrudan
// degistirilmez; farklar yalnizca onay sonrasi SayimFarkDuzeltme
// hareketleriyle deftere yazilir (Figma 'Sayim farki' ekrani).
// Durum gecisleri SayimDurumu kapali kumesiyle sinirlidir; terminal
// durumlar (Uygulandi/Iptal) DB'de de degisime kapalidir.
public sealed class StokSayim
{
    public const int GerekceAzamiUzunlugu = 200;

    private readonly List<StokSayimKalemi> kalemler = [];

    private StokSayim(Guid id, Guid isletmeId, Guid lokasyonId, string? gerekce)
    {
        Id = id;
        IsletmeId = isletmeId;
        LokasyonId = lokasyonId;
        Gerekce = gerekce;
    }

    public Guid Id { get; private set; }

    public Guid IsletmeId { get; private set; }

    public Guid LokasyonId { get; private set; }

    public SayimDurumu Durum { get; private set; }

    // Fark nedeni (Figma'daki 'Fark Nedeni' alani). Zorunlulugu
    // IsletmeOperasyonAyarlari'nin TenantOps kurali belirler; sayim
    // OnayaGonder cagrisina parametre olarak tasinir.
    public string? Gerekce { get; private set; }

    public DateTimeOffset OlusturmaZamani { get; private set; }

    public DateTimeOffset? GondermeZamani { get; private set; }

    public DateTimeOffset? OnayZamani { get; private set; }

    public DateTimeOffset? UygulamaZamani { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public IReadOnlyCollection<StokSayimKalemi> Kalemler => kalemler;

    public static StokSayim Olustur(
        Guid isletmeId, Guid lokasyonId, string? gerekce, DateTimeOffset simdi)
    {
        if (isletmeId == Guid.Empty)
        {
            throw new ArgumentException("Isletme kimligi bos olamaz.", nameof(isletmeId));
        }

        if (lokasyonId == Guid.Empty)
        {
            throw new ArgumentException("Lokasyon kimligi bos olamaz.", nameof(lokasyonId));
        }

        var sayim = new StokSayim(
            Guid.CreateVersion7(), isletmeId, lokasyonId, GerekceyiDogrula(gerekce));
        sayim.Durum = SayimDurumu.Acik;
        sayim.OlusturmaZamani = simdi.ToUniversalTime();
        return sayim;
    }

    // Sayim satiri ekler; her (tup turu, stok durumu) cifti tek satirdir.
    // sistemMiktari sayim anindaki projection snapshot'idir — fark
    // karari bu snapshot'a karsi verilir.
    public StokSayimKalemi KalemEkle(
        Guid tupTuruId, StokDurumu stokDurumu, int sayilanMiktar, int sistemMiktari)
    {
        DurumZorla(SayimDurumu.Acik);
        if (kalemler.Any(k => k.TupTuruId == tupTuruId && k.StokDurumu == stokDurumu))
        {
            throw new InvalidOperationException(
                "SAYIM_KALEM: ayni tup turu ve durum icin ikinci kalem eklenemez.");
        }

        var kalem = new StokSayimKalemi(
            Id, IsletmeId, tupTuruId, stokDurumu, sayilanMiktar, sistemMiktari);
        kalemler.Add(kalem);
        return kalem;
    }

    // Fark varsa yonetici onayina gonderir; farksiz sayim dogrudan
    // Uygulandi'ya gecer. gerekceZorunlu TenantOps politikasidir —
    // fark varken gerekcesiz gonderim reddedilir.
    public void OnayaGonder(DateTimeOffset simdi, bool gerekceZorunlu)
    {
        DurumZorla(SayimDurumu.Acik);
        if (kalemler.Count == 0)
        {
            throw new InvalidOperationException("SAYIM_KALEM: sayim en az bir kalem icerir.");
        }

        var farkVar = kalemler.Any(k => k.Fark != 0);
        if (gerekceZorunlu && farkVar && string.IsNullOrWhiteSpace(Gerekce))
        {
            throw new InvalidOperationException(
                "SAYIM_GEREKCE: farkli sayim icin fark nedeni zorunludur.");
        }

        GondermeZamani = simdi.ToUniversalTime();
        if (farkVar)
        {
            Durum = SayimDurumu.OnayBekliyor;
        }
        else
        {
            Durum = SayimDurumu.Uygulandi;
            UygulamaZamani = GondermeZamani;
        }
    }

    public void Onayla(DateTimeOffset simdi)
    {
        DurumZorla(SayimDurumu.OnayBekliyor);
        OnayZamani = simdi.ToUniversalTime();
        Durum = SayimDurumu.Onaylandi;
    }

    // Servis fark hareketlerini deftere yazdiktan sonra cagirir.
    public void UygulamaTamamlandi(DateTimeOffset simdi)
    {
        DurumZorla(SayimDurumu.Onaylandi);
        UygulamaZamani = simdi.ToUniversalTime();
        Durum = SayimDurumu.Uygulandi;
    }

    public void IptalEt(DateTimeOffset simdi)
    {
        if (Durum is SayimDurumu.Uygulandi or SayimDurumu.Iptal)
        {
            throw new InvalidOperationException(
                $"SAYIM_DURUM: {Durum} durumundaki sayim iptal edilemez.");
        }

        IptalZamani = simdi.ToUniversalTime();
        Durum = SayimDurumu.Iptal;
    }

    private void DurumZorla(SayimDurumu beklenen)
    {
        if (Durum != beklenen)
        {
            throw new InvalidOperationException(
                $"SAYIM_DURUM: islem {beklenen} durumu gerektirir, {Durum} durumunda.");
        }
    }

    private static string? GerekceyiDogrula(string? gerekce)
    {
        if (gerekce is null)
        {
            return null;
        }

        var normal = gerekce.Trim();
        if (normal.Length is 0 || normal.Length > GerekceAzamiUzunlugu)
        {
            throw new ArgumentException(
                $"Gerekce 1-{GerekceAzamiUzunlugu} karakter olmalidir.", nameof(gerekce));
        }

        return normal;
    }
}
