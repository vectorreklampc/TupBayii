using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-145 / SOT-ACC-002 (sozlesme §2.4): IGiderSozlesmesi
// implementasyonu. baglanti + islem cagiranin tek commit siniridir —
// gider kaydi ve kasa GiderOdemesi cikisi ayni tx'te yazilir
// (INV-FIN-003); herhangi bir adim duserse cagiran tum tx'i geri alir.
//
// Yazim sirasi: intent-key tekil okuma → isletme operasyon ayarlari
// fail-closed yetki kapisi (§2.4: politika satiri yoksa GIDER_YETKI) →
// acik vardiya cozumleme → gider insert (unique claim; eszamanli
// kaybeden kazananin commitli kaydini replay eder) → kasa
// GiderOdemesi 'gider:{id}:kasa' (KasaHareket uyarlayicisina delege —
// kasa/vardiya FOR UPDATE dogrulamasi oradadir). Gider icin belge no
// uretilmez (§5 defer); kayit once yazilir ki unique-ihlal
// kaybedeninin tx'inde yetim kasa satiri kalmasin.
//
// Ters akis: gider FOR UPDATE → IptalEdildi ise replay → ters kasa
// 'gider-ters:{id}' → kayit IptalEdildi — hepsi ayni tx'te
// (INV-FIN-002).
public sealed class GiderSozlesmeUyarlayici(DogrulanmisTenantBaglami tenantBaglami)
    : IGiderSozlesmesi
{
    private readonly DogrulanmisTenantBaglami tenantBaglami =
        tenantBaglami ?? throw new ArgumentNullException(nameof(tenantBaglami));

    public async Task<GiderSonucu> GiderYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid kasaId,
        string giderTuru,
        decimal tutar,
        string? aciklama,
        Guid kaydedenKullaniciId,
        string idempotencyAnahtari,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        if (isletmeId == Guid.Empty || kasaId == Guid.Empty ||
            kaydedenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "GIDER_KIMLIK: isletme, kasa ve kaydeden kullanici kimligi " +
                "bos olamaz.", nameof(isletmeId));
        }

        if (tutar <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(tutar), tutar, "GIDER_TUTAR: tutar pozitif olmalidir.");
        }

        if (!Enum.TryParse<GiderTuru>(giderTuru, ignoreCase: false, out var tur) ||
            !Enum.IsDefined(tur))
        {
            // Sozlesme §2.4: tur kapali kumedir; serbest metin tur yoktur.
            // IsDefined: TryParse sayisal string'i ("99") tanimdisi enum
            // degeri olarak kabul eder — kararli ret icin ayrica elenir.
            throw new InvalidOperationException(
                $"GIDER_TUR: gider turu kapali kume disindadir (gelen={giderTuru}).");
        }

        var isGunu = KasaHareket.IsGunuTuret(kayitZamani);
        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        var mevcut = await baglam.Giderler
            .SingleOrDefaultAsync(
                g => g.IsletmeId == isletmeId && g.IdempotencyAnahtari == idempotencyAnahtari,
                iptal);
        if (mevcut is not null)
        {
            if (GiderIcerikFarkliMi(
                mevcut, kasaId, tur, tutar, aciklama, kaydedenKullaniciId, isGunu))
            {
                throw new InvalidOperationException(
                    "IDEMPOTENCY_CONFLICT: ayni anahtar farkli gider icerigiyle tekrar geldi.");
            }

            return new GiderSonucu(mevcut.Id);
        }

        // Sozlesme §2.4 yetki kapisi: operasyon ayarlari satiri yoksa
        // gider yazimi fail-closed reddedilir (P09/P10 kalibi). Ayar
        // okumasi cagiranin tx'i icinde yapilir — committed deger
        // gecerlidir.
        bool ayarVar;
        await using (var komut = new NpgsqlCommand(
            "SELECT 1 FROM tup.isletme_operasyon_ayarlari WHERE isletme_id = @i",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem))
        {
            komut.Parameters.AddWithValue("@i", isletmeId);
            ayarVar = await komut.ExecuteScalarAsync(iptal) is not null;
        }

        if (!ayarVar)
        {
            throw new InvalidOperationException(
                "GIDER_YETKI: isletme operasyon yetki politikasi tanimli degil; " +
                "gider yazimi reddedildi.");
        }

        // Sozlesme §2.1: kasa + acik vardiya zorunlu. Durum dogrulamasi
        // kasa uyarlayicisinda FOR UPDATE ile tekrar yapilir.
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
                $"VARDIYA_YOK: kasada acik vardiya yok; gider kaydi yazilamaz ({kasaId}).");
        }

        var gider = Gider.Olustur(
            isletmeId, kasaId, vardiyaId.Value, tur, tutar, aciklama,
            kaydedenKullaniciId, idempotencyAnahtari, isGunu, kayitZamani);
        baglam.Giderler.Add(gider);
        try
        {
            // Savepoint: unique ihlali tx'i abort eder; geri alinmadan
            // recovery sorgusu 25P02 uretir.
            await islem.SaveAsync("gider_yaz", iptal);
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (UniqueIhlaliMi(hata, "ux_gider_idempotency"))
        {
            await islem.RollbackAsync("gider_yaz", CancellationToken.None);
            baglam.ChangeTracker.Clear();
            // Eszamanli ayni-anahtar yazim: kaybeden kazananin commitli
            // kaydini replay eder (ihlal goruldugunde satir commitlidir).
            var sahiplenen = await baglam.Giderler
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    g => g.IsletmeId == isletmeId && g.IdempotencyAnahtari == idempotencyAnahtari,
                    CancellationToken.None);
            if (sahiplenen is not null &&
                !GiderIcerikFarkliMi(
                    sahiplenen, kasaId, tur, tutar, aciklama, kaydedenKullaniciId, isGunu))
            {
                return new GiderSonucu(sahiplenen.Id);
            }

            throw new InvalidOperationException(
                "IDEMPOTENCY_CONFLICT: ayni anahtar farkli gider icerigiyle tekrar geldi.");
        }

        // Kasa Cikis — kasa/vardiya durum dogrulamasi uyarlayici icinde
        // FOR UPDATE ile yapilir; turetilmis anahtar tekil. Gider icin
        // belge no uretilmez (§5 defer).
        await new KasaHareketSozlesmeUyarlayici(tenantBaglami).GiderOdemeYazAsync(
            baglanti, islem, isletmeId, kasaId, vardiyaId.Value, tutar,
            belgeNo: null, aciklama: gider.Aciklama, $"gider:{gider.Id}:kasa", kayitZamani, iptal);

        return new GiderSonucu(gider.Id);
    }

    public async Task GiderTersYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid giderId,
        Guid iptalEdenKullaniciId,
        DateTimeOffset kayitZamani,
        CancellationToken iptal = default)
    {
        BaglantiDogrula(baglanti, islem);
        if (isletmeId == Guid.Empty || giderId == Guid.Empty ||
            iptalEdenKullaniciId == Guid.Empty)
        {
            throw new ArgumentException(
                "GIDER_KIMLIK: isletme, gider ve iptal eden kullanici " +
                "kimligi bos olamaz.", nameof(isletmeId));
        }

        await using var baglam = BaglamOlustur(baglanti);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        // Kayit FOR UPDATE — iptal ile yeni iptal serilestirilir.
        await KilitAlAsync(
            baglanti, islem,
            "SELECT id FROM tup.gider WHERE isletme_id = @i AND id = @k FOR UPDATE",
            isletmeId, giderId, iptal);

        var gider = await baglam.Giderler
            .SingleOrDefaultAsync(
                g => g.IsletmeId == isletmeId && g.Id == giderId, iptal);
        if (gider is null)
        {
            throw new InvalidOperationException(
                $"GIDER_YOK: gider kaydi bulunamadi ({giderId}).");
        }

        if (gider.Durum == GiderDurumu.IptalEdildi)
        {
            // Durum bariyeri replay olarak okunur — ikinci iptal etkisiz.
            return;
        }

        // Ters kasa: orijinal GiderOdemesi satirinin bagli tersi;
        // vardiya kilidi + tek-ters idempotency'si uyarlayicidadir.
        var orijinalKasa = await baglam.KasaHareketler
            .AsNoTracking()
            .SingleOrDefaultAsync(
                h => h.IsletmeId == isletmeId &&
                    h.IdempotencyAnahtari == $"gider:{giderId}:kasa", iptal);
        if (orijinalKasa is null)
        {
            throw new InvalidOperationException(
                $"GIDER_KASA_YOK: giderin kasa satiri bulunamadi ({giderId}).");
        }

        await new KasaHareketSozlesmeUyarlayici(tenantBaglami).TersKayitYazAsync(
            baglanti, islem, isletmeId, orijinalKasa.Id, $"gider-ters:{giderId}",
            kayitZamani, iptal);

        gider.IptalEt(iptalEdenKullaniciId, kayitZamani);
        await baglam.SaveChangesAsync(iptal);
    }

    public async Task<IReadOnlyList<GiderSatiri>> GiderListeleAsync(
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

        return await baglam.Giderler
            .AsNoTracking()
            .Where(g => g.IsletmeId == isletmeId && g.KasaId == kasaId && g.IsGunu == isGunu)
            .OrderBy(g => g.KayitZamani)
            .ThenBy(g => g.Id)
            .Select(g => new GiderSatiri(
                g.Id, g.KasaId, g.VardiyaId, g.Turu.ToString(), g.Tutar, g.Aciklama,
                g.Durum.ToString(), g.IdempotencyAnahtari, g.KaydedenKullaniciId,
                g.IsGunu, g.KayitZamani))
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

    private static bool GiderIcerikFarkliMi(
        Gider kayit, Guid kasaId, GiderTuru tur, decimal tutar,
        string? aciklama, Guid kaydedenKullaniciId, DateOnly isGunu)
    {
        var temizAciklama = string.IsNullOrWhiteSpace(aciklama) ? null : aciklama.Trim();
        return kayit.KasaId != kasaId || kayit.Turu != tur ||
            kayit.Tutar != tutar || kayit.Aciklama != temizAciklama ||
            kayit.KaydedenKullaniciId != kaydedenKullaniciId || kayit.IsGunu != isGunu;
    }

    private static bool UniqueIhlaliMi(DbUpdateException hata, string kisitAdi) =>
        hata.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var ad,
        } && ad == kisitAdi;
}
