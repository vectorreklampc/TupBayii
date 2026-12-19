using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Orders.Domain;
using TupBayiProje.Moduller.Pricing.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Sozlesmeler;

namespace TupBayiProje.Moduller.Orders.Altyapi;

// TBP-131 / SOT-ORD-001..002 + Siparis-Teslimat-Filo sozlesmesi 2.1:
// telefonla hizli siparisin tek-transaction orchestration'i — belge no,
// musteri/adres/lokasyon dogrulamasi ve kalem fiyat snapshot'lari ayni
// commit sinirinda yasar; kismi commit gorunmez (FIYAT_YOK'ta hicbir iz
// kalmaz, belge sayaci bile artmaz).
// Idempotency: siparis:{key} intent-key — ayni anahtar + ayni istek tek
// mantiksal sonuc; farkli istek kararli SIPARIS_IDEMPOTENCY_CONFLICT.
// Sahip okumalari (musteri/adres/lokasyon) cagiranin tx'inde salt-okunur
// yapilir; fiyat cozumu Pricing contract'indan gelir.
public sealed class SiparisServisi(
    OrdersTenantVeritabaniBaglami baglam,
    IFiyatCozumlemeSozlesmesi fiyatCozumleme,
    IBelgeNumaraSozlesmesi belgeNumara)
{
    public sealed record SiparisKalemiGirdisi(Guid UrunId, Guid TupTuruId, int Miktar);

    // Atomik siparis olusturma — Olusturuldu durumunda dogar; kalemler
    // fiyat snapshot'iyla birlikte ayni commit'te yazilir.
    public async Task<Siparis> OlusturAsync(
        Guid isletmeId,
        Guid musteriId,
        Guid musteriAdresId,
        Guid musteriLokasyonId,
        IReadOnlyList<SiparisKalemiGirdisi> kalemler,
        string idempotencyAnahtari,
        DateTimeOffset simdi,
        string? siparisNotu = null,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(kalemler);
        var istekOzeti = IstekOzetiHesapla(
            musteriId, musteriAdresId, musteriLokasyonId, kalemler, siparisNotu);
        var mevcut = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
        if (mevcut is not null)
        {
            return ReplayVeyaCakis(mevcut, istekOzeti);
        }

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        await AcikTutAsync(baglanti, iptal);
        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        try
        {
            await ReferanslariDogrulaAsync(
                baglanti, islem, isletmeId, musteriId, musteriAdresId,
                musteriLokasyonId, iptal);
            if (kalemler.Count == 0)
            {
                throw new InvalidOperationException(
                    "SIPARIS_KALEM: siparis en az bir kalem gerektirir.");
            }

            await KalemleriDogrulaAsync(baglanti, islem, isletmeId, kalemler, iptal);

            // Belge no ancak tum girdi dogrulamalari gectikten sonra
            // alinir — reddedilen istek sayac harcamaz.
            var belgeNo = await belgeNumara.SonrakiSiparisNumarasiAsync(
                baglanti, islem, isletmeId, simdi.Year, iptal);

            var siparis = Siparis.Olustur(
                isletmeId, musteriId, musteriAdresId, musteriLokasyonId,
                belgeNo, siparisNotu, idempotencyAnahtari, istekOzeti, simdi);
            foreach (var girdi in kalemler)
            {
                var fiyat = await fiyatCozumleme.CozAsync(
                    baglanti, islem, isletmeId, musteriId, girdi.UrunId, iptal);
                siparis.KalemEkle(
                    girdi.UrunId,
                    girdi.TupTuruId,
                    girdi.Miktar,
                    fiyat.BirimFiyat,
                    fiyat.KaynakTuru == FiyatKaynakTuru.MusteriOzel
                        ? SiparisFiyatKaynakTuru.MusteriOzel
                        : SiparisFiyatKaynakTuru.Liste,
                    fiyat.KaynakId);
            }

            siparis.ToplamiYenidenHesapla();

            await baglam.Database.UseTransactionAsync(islem, iptal);
            baglam.Siparisler.Add(siparis);
            await baglam.SaveChangesAsync(iptal);
            await islem.CommitAsync(iptal);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            return siparis;
        }
        catch (DbUpdateException hata) when (IdempotencyCakismasiMi(hata))
        {
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            // Kaybeden yarisanin Added entity'si izleyicide ghost kalir;
            // replay sorgusu DB'den izlemesiz okunur (codex P1).
            baglam.ChangeTracker.Clear();
            var sahiplenen = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
            if (sahiplenen is null)
            {
                throw;
            }

            return ReplayVeyaCakis(sahiplenen, istekOzeti);
        }
        catch
        {
            // Her basarisizlikta acik kalan islem geri alinir; aksi halde
            // pooled baglanti aborted tx ile havuza doner (codex P1).
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            throw;
        }
    }

    // Kalem referanslari: urun aktif ve turu 'Tup' olmali, tup_turu aktif
    // olmali. urun->tup_turu kanonik eslesmesi henuz tanimli degil
    // (UrunTuru yorumu: mantiksal referans ileride baglanacak) —
    // eslestirme satis emsalinde oldugu gibi operasyonel girdidir;
    // zorlanabilen invariant urun turunun silindir urunu olmasidir.
    private static async Task KalemleriDogrulaAsync(
        NpgsqlConnection baglanti,
        NpgsqlTransaction islem,
        Guid isletmeId,
        IReadOnlyList<SiparisKalemiGirdisi> kalemler,
        CancellationToken iptal)
    {
        var urunler = kalemler.Select(kalem => kalem.UrunId).Distinct().ToArray();
        var turler = kalemler.Select(kalem => kalem.TupTuruId).Distinct().ToArray();
        await using var komut = new NpgsqlCommand(
            "SELECT " +
            "(SELECT count(*) FROM tup.urun " +
            "WHERE isletme_id = @i AND id = ANY(@u) AND turu = 'Tup' " +
            "AND pasiflestirme_zamani IS NULL), " +
            "(SELECT count(*) FROM tup.tup_turu " +
            "WHERE isletme_id = @i AND id = ANY(@t) " +
            "AND pasiflestirme_zamani IS NULL)",
            baglanti,
            islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.Add(new NpgsqlParameter("@u", urunler));
        komut.Parameters.Add(new NpgsqlParameter("@t", turler));

        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            return;
        }

        if (okuyucu.GetInt64(0) != urunler.Length)
        {
            throw new InvalidOperationException(
                "SIPARIS_URUN: tum kalemler aktif tup turunde urun gerektirir.");
        }

        if (okuyucu.GetInt64(1) != turler.Length)
        {
            throw new InvalidOperationException(
                "SIPARIS_TUP_TURU: tum kalemler aktif tup turu gerektirir.");
        }
    }

    // Salt-okunur dogrulamalar — sahip tablolarina yazma yok; FK'ler de
    // ayrica zorlar, burada erken + okunur kararli hata uretilir.
    private static async Task ReferanslariDogrulaAsync(
        NpgsqlConnection baglanti,
        NpgsqlTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid musteriAdresId,
        Guid musteriLokasyonId,
        CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT " +
            "EXISTS (SELECT 1 FROM tup.musteri " +
            "WHERE isletme_id = @i AND id = @m AND pasiflestirme_zamani IS NULL) AS musteri, " +
            "EXISTS (SELECT 1 FROM tup.musteri_adresi " +
            "WHERE isletme_id = @i AND musteri_id = @m AND id = @a " +
            "AND pasiflestirme_zamani IS NULL) AS adres, " +
            "EXISTS (SELECT 1 FROM tup.stok_lokasyon " +
            "WHERE isletme_id = @i AND id = @l AND turu = 'Musteri' AND musteri_id = @m " +
            "AND pasiflestirme_zamani IS NULL) AS lokasyon",
            baglanti,
            islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@m", musteriId);
        komut.Parameters.AddWithValue("@a", musteriAdresId);
        komut.Parameters.AddWithValue("@l", musteriLokasyonId);

        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            return;
        }

        if (!okuyucu.GetBoolean(0))
        {
            throw new InvalidOperationException(
                $"SIPARIS_MUSTERI: aktif musteri bulunamadi ({musteriId}).");
        }

        if (!okuyucu.GetBoolean(1))
        {
            throw new InvalidOperationException(
                $"SIPARIS_ADRES: musteriye ait aktif adres bulunamadi ({musteriAdresId}).");
        }

        if (!okuyucu.GetBoolean(2))
        {
            throw new InvalidOperationException(
                $"SIPARIS_LOKASYON: musteriye ait aktif stok lokasyonu " +
                $"bulunamadi ({musteriLokasyonId}).");
        }
    }

    private async Task<Siparis?> IdempotencydenGetirAsync(
        Guid isletmeId, string idempotencyAnahtari, CancellationToken iptal) =>
        await baglam.Siparisler
            .AsNoTracking()
            .Include(siparis => siparis.Kalemler)
            .SingleOrDefaultAsync(
                siparis => siparis.IsletmeId == isletmeId &&
                           siparis.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);

    private static Siparis ReplayVeyaCakis(Siparis mevcut, string istekOzeti)
    {
        // Ayni anahtar + ayni payload tek mantiksal sonuc — mevcut
        // kayit replay edilir; farkli payload kararli conflict.
        return mevcut.IstekOzeti == istekOzeti
            ? mevcut
            : throw new InvalidOperationException(
                "SIPARIS_IDEMPOTENCY_CONFLICT: ayni anahtar farkli istekle tekrarlandi.");
    }

    private static bool IdempotencyCakismasiMi(DbUpdateException hata) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains("ux_siparis_idempotency") == true ||
         pg.Message.Contains("ux_siparis_idempotency"));

    private static string IstekOzetiHesapla(
        Guid musteriId,
        Guid musteriAdresId,
        Guid musteriLokasyonId,
        IReadOnlyList<SiparisKalemiGirdisi> kalemler,
        string? siparisNotu)
    {
        var duz = new StringBuilder();
        duz.Append(musteriId.ToString("D"))
            .Append('|').Append(musteriAdresId.ToString("D"))
            .Append('|').Append(musteriLokasyonId.ToString("D"));
        foreach (var kalem in kalemler)
        {
            duz.Append('|').Append(kalem.UrunId.ToString("D"))
                .Append(':').Append(kalem.TupTuruId.ToString("D"))
                .Append(':').Append(kalem.Miktar.ToString(CultureInfo.InvariantCulture));
        }

        duz.Append("||").Append((siparisNotu ?? string.Empty).Trim());
        return Convert.ToHexString(
            SHA256.HashData(Encoding.UTF8.GetBytes(duz.ToString())));
    }

    private static async Task AcikTutAsync(NpgsqlConnection baglanti, CancellationToken iptal)
    {
        if (baglanti.State == System.Data.ConnectionState.Closed)
        {
            await baglanti.OpenAsync(iptal);
        }
    }
}
