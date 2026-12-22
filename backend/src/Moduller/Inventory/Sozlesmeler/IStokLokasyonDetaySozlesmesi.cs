using System.Data.Common;

namespace TupBayiProje.Moduller.Inventory.Sozlesmeler;

// TBP-182 / SOT-INV-002/003 + Rapor-ve-Bildirim sozlesmesi 2-3:
// fiziksel stok gerceginin sahibi Inventory movement ledger'idir; bu
// sozlesme ledger'dan turetilmis StokBakiye projection'ini lokasyon
// kimligiyle (StokLokasyon turu + sahiplik referanslari) detayli
// okur — yeni bir authoritative kaynak uretmez, state degistirmez.
// Depo/Arac/Musteri lokasyon ayrimi LokasyonTuru'nun kapali kumesiyle
// korunur; arac kimligi Fleet'in, depo/musteri kimlikleri kendi sahip
// domain'lerinin referansidir — bu sozlesme etiket/ad cozmez.
public sealed record StokLokasyonSatiri(
    Guid LokasyonId,
    string LokasyonTuru,
    Guid? DepoId,
    Guid? AracId,
    Guid? MusteriId,
    Guid? TupTuruId,
    int DoluAdet,
    int BosAdet,
    DateTimeOffset? GuncellemeZamani);

public interface IStokLokasyonDetaySozlesmesi
{
    // Isletmenin tum lokasyonlarinin tup-turu x durum bakiyelerini
    // dondurur; hic hareket gormemis lokasyon tupTuruId/guncelleme
    // null ve 0/0 sayimla tek satir uretir. GuncellemeZamani bakiye
    // satirinin son ledger etkisinin damgasidir — cagiran
    // kaynakVersiyon olarak kullanabilir.
    Task<IReadOnlyList<StokLokasyonSatiri>> ListeAsync(
        DbConnection baglanti,
        Guid isletmeId,
        CancellationToken iptal = default);
}
