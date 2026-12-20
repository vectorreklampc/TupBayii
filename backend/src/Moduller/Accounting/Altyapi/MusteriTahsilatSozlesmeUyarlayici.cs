using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.TenantOperations.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-144 / SOT-ACC-002 (sozlesme §2.3): IMusteriTahsilatSozlesmesi
// implementasyonu. baglanti + islem cagiranin tek commit siniridir —
// cari Alacak, kasa Giris ve tahsilat makbuzu ayni tx'te yazilir
// (INV-FIN-003); herhangi bir adim duserse cagiran tum tx'i geri alir.
//
// Yazim sirasi: intent-key tekil okuma → musteri advisory lock
// (20261214 — satis/teslimat posting'iyle ayni namespace; INV-FIN-003)
// → acik vardiya cozumleme → TAH-* belge no → tahsilat insert
// (unique claim; eszamanli kaybeden kazananin commitli kaydini replay
// eder) → cari Alacak 'tahsilat:{id}' → kasa MusteriTahsilat
// 'tahsilat:{id}:kasa' (KasaHareket uyarlayicisina delege — kasa/vardiya
// FOR UPDATE dogrulamasi oradadir). Makbuz once yazilir ki unique-
// ihlal kaybedeninin tx'inde yetim cari/kasa satiri kalmasin.
//
// Ters akis: tahsilat FOR UPDATE → IptalEdildi ise replay → advisory
// lock → ters cari 'tahsilat:{id}:ters' → ters kasa 'tahsilat-ters:{id}'
// → makbuz IptalEdildi — hepsi ayni tx'te (INV-FIN-002).
public sealed class MusteriTahsilatSozlesmeUyarlayici(
    DogrulanmisTenantBaglami tenantBaglami,
    IBelgeNumaraSozlesmesi belgeNumara)
    : IMusteriTahsilatSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    private readonly IBelgeNumaraSozlesmesi belgeNumara =
        belgeNumara ?? throw new ArgumentNullException(nameof(belgeNumara));

    public async Task<TahsilatSonucu> TahsilatYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid musteriId,
        Guid kasaId,
        decimal tutar,
        string odemeTuru,
        Guid kaydedenKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        if (isletmeId == Guid.Empty || musteriId == Guid.Empty || kasaId == Guid.Empty ||
            kaydedenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "TAHSILAT_KIMLIK: isletme, musteri, kasa ve kaydeden kullanici " +
                "kimligi bos olamaz.", nameof(isletmeId));
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), tutar, "TAHSILAT_TUTAR: tutar pozitif olmalidir.");
        }

        if (!Enum.TryParse<TahsilatOdemeTuru>(odemeTuru, ignoreCase: false, out var tur) ||
            tur == TahsilatOdemeTuru.Cari)
        {
            // Sozlesme §2.3: kapali kume Nakit/Kart/Banka; Cari mahsup
            // akisi bu fazda tanimli degildir.
            throw new InvalidOperationException(
                $"TAHSILAT_TUR: odeme turu Nakit/Kart/Banka olmalidir (gelen={odemeTuru}).");
        }

        var isGunu = KasaHareket.IsGunuTuret(kayitZamani);
        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.Tahsilatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);
        if (mevcut is not null)
        {
            if (TahsilatIcerikFarkliMi(
                mevcut, musteriId, kasaId, tutar, tur, kaydedenKullaniciId, isGunu))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli tahsilat icerigiyle tekrar geldi.");
            }

            return new TahsilatSonucu(mevcut.Id, mevcut.BelgeNo);
        }

        // Satis/teslimat posting'iyle ayni kilit namespace'i — ayni
        // musterinin cari degerlendirmesi tum yollarda serilestirilir.
        await baglam.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({musteriId.ToString()}))",
            iptal);

        // Sozlesme §2.1: kasa + acik vardiya zorunlu. Vardiya cozumleme
        // sahip-call'dir; durum dogrulamasi kasa uyarlayicisinda FOR
        // UPDATE ile tekrar yapilir.
        Guid? vardiyaId;
        await using (var komut = new NpgsqlCommand(
            "SELECT id FROM tup.vardiya " +
            "WHERE isletme_id = @i AND kasa_id = @k AND durum = 'Acik'",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem))
        {
            komut.Parameters.AddWithValue("@i", isletmeId);
            komut.Parameters.AddWithValue("@k", kasaId);
            vardiyaId = (Guid?)await komut.ExecuteScalarAsync(iptal);
        }

        if (vardiyaId is null)
        {
            throw new InvalidOperationException(
                $"VARDIYA_YOK: kasada acik vardiya yok; tahsilat makbuzu yazilamaz ({kasaId}).");
        }

        var belgeNo = await belgeNumara.SonrakiTahsilatNumarasiAsync(
            baglanti, islem, isletmeId, kayitZamani.Year, iptal);

        var tahsilat = Tahsilat.Olustur(
            isletmeId, musteriId, kasaId, vardiyaId.Value, tutar, tur, belgeNo,
            kaydedenKullaniciId, idempotencyAnahtari, isGunu, kayitZamani);
        baglam.Tahsilatlar.Add(tahsilat);
        try
        {
            // Savepoint: unique ihlali tx'i abort eder; geri alinmadan
            // recovery sorgusu 25P02 uretir.
            await islem.SaveAsync("tahsilat_yaz", iptal);
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_tahsilat_idempotency"))
        {
            await islem.RollbackAsync("tahsilat_yaz", CancellationToken.None);
            baglam.ChangeTracker.Clear();
            // Eszamanli ayni-anahtar yazim: kaybeden kazananin commitli
            // kaydini replay eder (ihlal goruldugunde satir commitlidir).
            var sahiplenen = await baglam.Tahsilatlar
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    t => t.IsletmeId == isletmeId && t.IdempotencyAnahtari == idempotencyAnahtari,
                    CancellationToken.None);
            if (sahiplenen is not null &&
                !TahsilatIcerikFarkliMi(
                    sahiplenen, musteriId, kasaId, tutar, tur, kaydedenKullaniciId, isGunu))
            {
                return new TahsilatSonucu(sahiplenen.Id, sahiplenen.BelgeNo);
            }

            throw new InvalidOperationException(
                "IDEMPOTENCY_CONFLICT: ayni anahtar farkli tahsilat icerigiyle tekrar geldi.");
        }

        // Cari Alacak — 'tahsilat:{tahsilatId}' turetilmis anahtar;
        // Alacak tureti mevcut borcu azaltir (P08 isaret kurali ayni).
        baglam.CariHareketler.Add(
            CariHareket.Olustur(
                isletmeId, musteriId, CariHareketTuru.Alacak, tutar, belgeNo,
                "Musteri tahsilat", $"tahsilat:{tahsilat.Id}", kayitZamani));
        await baglam.SaveChangesAsync(iptal);

        // Kasa Giris — kasa/vardiya durum dogrulamasi uyarlayici icinde
        // FOR UPDATE ile yapilir; turetilmis anahtar tekil.
        await new KasaHareketSozlesmeUyarlayici(tenantBaglami).MusteriTahsilatYazAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId.Value, tutar, tur.ToString(),
            belgeNo,
            $"tahsilat:{tahsilat.Id}:kasa", kayitZamani, iptal);

        return new TahsilatSonucu(tahsilat.Id, belgeNo);
    }

    public async Task TahsilatTersYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid tahsilatId,
        Guid iptalEdenKullaniciId,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        if (isletmeId == Guid.Empty || tahsilatId == Guid.Empty ||
            iptalEdenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "TAHSILAT_KIMLIK: isletme, tahsilat ve iptal eden kullanici " +
                "kimligi bos olamaz.", nameof(isletmeId));
        }

        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        // Makbuz FOR UPDATE — iptal ile yeni iptal serilestirilir.
        await KilitAlAsync(
            baglanti, islem,
            "SELECT id FROM tup.tahsilat WHERE isletme_id = @i AND id = @k FOR UPDATE",
            isletmeId, tahsilatId, iptal);

        var tahsilat = await baglam.Tahsilatlar
            .SingleOrDefaultAsync(
                t => t.IsletmeId == isletmeId && t.Id == tahsilatId, iptal);
        if (tahsilat is null)
        {
            throw new InvalidOperationException(
                $"TAHSILAT_YOK: tahsilat makbuzu bulunamadi ({tahsilatId}).");
        }

        if (tahsilat.Durum == TahsilatDurumu.IptalEdildi)
        {
            // Durum bariyeri replay olarak okunur — ikinci iptal etkisiz.
            return;
        }

        await baglam.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(20261214, hashtext({tahsilat.MusteriId.ToString()}))",
            iptal);

        // Ters cari: orijinal Alacak satirinin bagli tersi Borc olarak
        // yazilir (TersKayitOlustur turu cevirir); 'tahsilat:{id}:ters'
        // turetilmis anahtari ve ux_cari_ters_tek ikinci etkiyi engeller.
        var orijinalCariId = $"tahsilat:{tahsilatId}";
        var orijinalCari = await baglam.CariHareketler
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId && h.IdempotencyAnahtari == orijinalCariId, iptal);
        if (orijinalCari is null)
        {
            throw new InvalidOperationException(
                $"TAHSILAT_CARI_YOK: tahsilatin cari satiri bulunamadi ({tahsilatId}).");
        }

        await KilitAlAsync(
            baglanti, islem,
            "SELECT id FROM tup.cari_hareket WHERE isletme_id = @i AND id = @k FOR UPDATE",
            isletmeId, orijinalCari.Id, iptal);

        var cariTersVar = await baglam.CariHareketler
            .AnyAsync(
                h => h.IsletmeId == isletmeId && h.TersKayitId == orijinalCari.Id, iptal);
        if (!cariTersVar)
        {
            baglam.CariHareketler.Add(
                CariHareket.TersKayitOlustur(
                    orijinalCari, $"tahsilat:{tahsilatId}:ters", kayitZamani));
            await baglam.SaveChangesAsync(iptal);
        }

        // Ters kasa: orijinal MusteriTahsilat satirinin bagli tersi;
        // vardiya kilidi + tek-ters idempotency'si uyarlayicidadir.
        var orijinalKasa = await baglam.KasaHareketler
            .AsNoTracking()
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId &&
                    h.IdempotencyAnahtari == $"tahsilat:{tahsilatId}:kasa", iptal);
        if (orijinalKasa is null)
        {
            throw new InvalidOperationException(
                $"TAHSILAT_KASA_YOK: tahsilatin kasa satiri bulunamadi ({tahsilatId}).");
        }

        await new KasaHareketSozlesmeUyarlayici(tenantBaglami).TersKayitYazAsync(
            baglanti, islem, isletmeId, orijinalKasa.Id, $"tahsilat-ters:{tahsilatId}",
            kayitZamani, iptal);

        tahsilat.IptalEt(iptalEdenKullaniciId, kayitZamani);
        await baglam.SaveChangesAsync(iptal);
    }

    public async Task<IReadOnlyList<TahsilatSatiri>> TahsilatListeleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        await using var baglam = BaglamOlustur(baglanti);
        if (islem is not null)
        {
            await baglam.Database.UseTransactionAsync(islem, iptal);
        }

        return await baglam.Tahsilatlar
            .AsNoTracking()
            .Where(t => t.IsletmeId == isletmeId && t.KasaId == kasaId && t.IsGunu == isGunu)
            .OrderBy(t => t.KayitZamani)
            .ThenBy(t => t.Id)
            .Select(t => new TahsilatSatiri(
                t.Id, t.MusteriId, t.KasaId, t.VardiyaId, t.Tutar, t.OdemeTuru.ToString(),
                t.BelgeNo, t.Durum.ToString(), t.IdempotencyAnahtari, t.KaydedenKullaniciId,
                t.IsGunu, t.KayitZamani))
            .ToListAsync(iptal);
    }

    private AccountingTenantVeritabaniBaglami BaglamOlustur(DbConnection baglanti)
    {
        var secenekler = new DbContextOptionsBuilder<AccountingTenantVeritabaniBaglami>()
            .UseNpgsql(baglanti)
            .Options;
        return new AccountingTenantVeritabaniBaglami(secenekler, tenantBaglami);
    }

    private static void BaglantiDogrula(DbConnection baglanti, DbTransaction islem)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        if (islem.Connection != baglanti)
        {
            throw new ArgumentException(
                "Islem baglantisi verilen baglantiyla ayni olmalidir.", nameof(islem));
        }
    }

    private static async Task KilitAlAsync(
        DbConnection baglanti, DbTransaction islem, string sql,
        Guid isletmeId, Guid id, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            sql, (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", id);
        await komut.ExecuteNonQueryAsync(iptal);
    }

    private static bool TahsilatIcerikFarkliMi(
        Tahsilat kayit, Guid musteriId, Guid kasaId, decimal tutar,
        TahsilatOdemeTuru odemeTuru, Guid kaydedenKullaniciId, DateOnly isGunu) =>
        kayit.MusteriId != musteriId || kayit.KasaId != kasaId ||
        kayit.Tutar != tutar || kayit.OdemeTuru != odemeTuru ||
        kayit.KaydedenKullaniciId != kaydedenKullaniciId || kayit.IsGunu != isGunu;

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisitAdi) =>
        hata.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var ad,
        } && ad == kisitAdi;
}
