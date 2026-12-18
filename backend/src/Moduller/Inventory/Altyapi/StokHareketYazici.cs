using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Domain;

namespace TupBayiProje.Moduller.Inventory.Altyapi;

// SOT-INV-002 / SOT-CYL-001: hareket defterinin tek yazma sinifi. Hareket
// turu canonical sozlukten enum olarak alinir — yerel tur string'i
// uretilemez. Lokasyon yonu ve taraf durumlari her turun kapali
// kuralidir; kayit defter insert'i ve projection guncellemesi EF
// SaveChanges'in tek transaction'i + DB trigger'iyla atomik yazilir.
public sealed class StokHareketYazici(InventoryTenantVeritabaniBaglami baglam)
{
    public async Task<StokHareket> YazAsync(
        Guid isletmeId,
        Guid tupTuruId,
        HareketTuru turu,
        Guid? kaynakLokasyonId,
        StokDurumu? kaynakDurumu,
        Guid? hedefLokasyonId,
        StokDurumu? hedefDurumu,
        int miktar,
        string hareketAnahtari,
        Guid? tersKayitId = null,
        CancellationToken cancellationToken = default)
    {
        var kural = YonKurali(turu);
        // Yasak taraf: tek-tarafli turlerde fazladan lokasyon verilemez;
        // aksi halde kayit canonical turunde gizli bir transfere donusur.
        if (kural.KaynakYasak && kaynakLokasyonId.HasValue)
        {
            throw new InvalidOperationException(
                $"STOK_YON: {turu} hareket turunde kaynak lokasyonu kullanilamaz.");
        }

        if (kural.HedefYasak && hedefLokasyonId.HasValue)
        {
            throw new InvalidOperationException(
                $"STOK_YON: {turu} hareket turunde hedef lokasyonu kullanilamaz.");
        }

        // TekTaraf: tam bir taraf zorunludur (sayim duzeltmesi ya kaynaktan
        // duser ya hedefe ekler; iki tarafli yazim transfer demektir).
        if (kural.TekTaraf && kaynakLokasyonId.HasValue == hedefLokasyonId.HasValue)
        {
            throw new InvalidOperationException(
                $"STOK_YON: {turu} hareket turu tam bir taraf gerektirir.");
        }

        await TarafDogrulaAsync(kaynakLokasyonId, kaynakDurumu, kural.Kaynak, "kaynak", cancellationToken);
        await TarafDogrulaAsync(hedefLokasyonId, hedefDurumu, kural.Hedef, "hedef", cancellationToken);

        if (kural.AyniDurum && kaynakDurumu != hedefDurumu)
        {
            // Transferde tasianan tupler aynidir; durumlari esit olmalidir.
            throw new InvalidOperationException(
                "STOK_DURUM: transfer hareketinde kaynak ve hedef durumu ayni olmalidir.");
        }

        var hareket = StokHareket.Olustur(
            isletmeId,
            tupTuruId,
            turu.ToString(),
            kaynakLokasyonId,
            kaynakDurumu,
            hedefLokasyonId,
            hedefDurumu,
            miktar,
            hareketAnahtari,
            tersKayitId,
            DateTimeOffset.UtcNow);

        baglam.StokHareketler.Add(hareket);
        await baglam.SaveChangesAsync(cancellationToken);
        return hareket;
    }

    // Her hareket turunun kapali yon kurali: beklenen lokasyon turu +
    // taraf durumu. Durum null ise serbesttir (tur kuralina gore
    // degisir); null lokasyon turu serbest ama durum belirtilmisse
    // taraf zorunludur.
    private static TarafKurali YonKurali(HareketTuru turu) => turu switch
    {
        // Tedarikciden depoya dolu kabul — yalniz hedef taraf.
        HareketTuru.TedariktenDoluKabul => new TarafKurali(
            null, new TarafBeklenti(LokasyonTuru.Depo, StokDurumu.Dolu), KaynakYasak: true),
        // Depodan tedarikciye bos iade — yalniz kaynak taraf.
        HareketTuru.TedarikciyeBosIade => new TarafKurali(
            new TarafBeklenti(LokasyonTuru.Depo, StokDurumu.Bos), null, HedefYasak: true),
        // Transferlerde tup durumu iki tarafta aynidir (dolu veya bos);
        // esitlik AyniDurum bayragiyla zorlanir.
        HareketTuru.DepodanAraca => new TarafKurali(
            new TarafBeklenti(LokasyonTuru.Depo, null), new TarafBeklenti(LokasyonTuru.Arac, null), AyniDurum: true),
        HareketTuru.AractanDepoya => new TarafKurali(
            new TarafBeklenti(LokasyonTuru.Arac, null), new TarafBeklenti(LokasyonTuru.Depo, null), AyniDurum: true),
        // Teslim: arac dolu duser, musterinin dolu emaneti artar.
        HareketTuru.AractanMusteriyeTeslim => new TarafKurali(
            new TarafBeklenti(LokasyonTuru.Arac, StokDurumu.Dolu),
            new TarafBeklenti(LokasyonTuru.Musteri, StokDurumu.Dolu)),
        // Bos alim: musterinin dolu emaneti duser, araca bos girer.
        HareketTuru.MusteridenBosAlim => new TarafKurali(
            new TarafBeklenti(LokasyonTuru.Musteri, StokDurumu.Dolu),
            new TarafBeklenti(LokasyonTuru.Arac, StokDurumu.Bos)),
        // Sayim farki tek tarafli duzeltmedir (SOT-INV-004).
        HareketTuru.SayimFarkDuzeltme => new TarafKurali(null, null, TekTaraf: true),
        // Ters kayit orijinal hareketin lokasyon ciftini tasir.
        HareketTuru.TersKayit => new TarafKurali(null, null),
        _ => throw new ArgumentOutOfRangeException(nameof(turu), "Bilinmeyen hareket turu."),
    };

    private async Task TarafDogrulaAsync(
        Guid? lokasyonId, StokDurumu? durum, TarafBeklenti? beklenti, string taraf,
        CancellationToken cancellationToken)
    {
        if (beklenti.HasValue && !lokasyonId.HasValue)
        {
            throw new InvalidOperationException(
                $"STOK_YON: hareket turu {taraf} lokasyonu gerektirir.");
        }

        if (beklenti?.Durum is { } beklenenDurum && durum != beklenenDurum)
        {
            throw new InvalidOperationException(
                $"STOK_DURUM: {taraf} tarafinin durumu {beklenenDurum} olmalidir, {durum?.ToString() ?? "null"} geldi.");
        }

        if (!lokasyonId.HasValue)
        {
            return;
        }

        var lokasyonTuru = await baglam.StokLokasyonlar
            .Where(lokasyon => lokasyon.Id == lokasyonId.Value)
            .Select(lokasyon => (LokasyonTuru?)lokasyon.Turu)
            .SingleOrDefaultAsync(cancellationToken);

        if (!lokasyonTuru.HasValue)
        {
            throw new InvalidOperationException($"STOK_LOKASYON: {taraf} lokasyonu bulunamadi.");
        }

        if (beklenti?.LokasyonTuru is { } beklenenLokasyon && lokasyonTuru != beklenenLokasyon)
        {
            throw new InvalidOperationException(
                $"STOK_YON: {taraf} lokasyonu {beklenenLokasyon} turunde olmalidir, {lokasyonTuru} geldi.");
        }
    }

    private readonly record struct TarafKurali(
        TarafBeklenti? Kaynak,
        TarafBeklenti? Hedef,
        bool AyniDurum = false,
        bool KaynakYasak = false,
        bool HedefYasak = false,
        bool TekTaraf = false);

    private readonly record struct TarafBeklenti(LokasyonTuru? LokasyonTuru, StokDurumu? Durum);
}
