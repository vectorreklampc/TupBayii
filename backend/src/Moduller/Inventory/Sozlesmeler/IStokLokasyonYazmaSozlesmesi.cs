using System.Data.Common;

namespace TupBayiProje.Moduller.Inventory.Sozlesmeler;

// SOT-INV-001 sahip yazma sozlesmesi (TBP-96 duzeltme / Tenant-ana-verisi
// plani Paket A): stok lokasyonunun kimlik kaydinin sahibi Inventory'dir;
// diger moduller lokasyonu yalniz bu contract uzerinden acar — paralel
// lokasyon kimligi uretemez veya Inventory tablosuna dogrudan yazamaz.
// baglanti + islem cagiranin actigi tek NpgsqlConnection + transaction'dir;
// implementasyon kendi baglamini ayni tx'e enlist eder, boylece lokasyon
// yazimi cagiranin kaydiyla tek commit sinirinda atomik olur.
public interface IStokLokasyonYazmaSozlesmesi
{
    // Aktif bir Musteri lokasyonu acar ve kimligini dondurur. Ayni
    // musterinin ikinci aktif lokasyonu ux_lokasyon_musteri_aktif kismi
    // unique indeksiyle veri katmaninda reddedilir (check-then-act yok);
    // ihlal DbUpdateException olarak cagirana duser ve cagiranin
    // transaction'ini rollback'e zorlar.
    Task<Guid> MusteriLokasyonuAcAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        DateTimeOffset simdi,
        CancellationToken iptal = default);
}
