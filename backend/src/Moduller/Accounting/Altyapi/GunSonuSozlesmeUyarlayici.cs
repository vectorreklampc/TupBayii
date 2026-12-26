using System.Data.Common;
using System.Diagnostics;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Domain;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;

namespace TupBayiProje.Moduller.Accounting.Altyapi;

// TBP-146 + TBP-147 / SOT-ACC-002 (sozlesme §2.6): IGunSonuSozlesmesi
// uyarlayicisi. Beklenen kasa ozeti kasa_hareket defterinden tek SQL ile
// turetilir; sayim/fark/onay akisi (kasa, is_gunu) unique claim'i +
// FOR UPDATE kilit sirasi (once kasa, sonra gun_sonu) uzerinden yurur.
public sealed class GunSonuSozlesmeUyarlayici : IGunSonuSozlesmesi
{
    // Fiziksel nakit: odeme_turu NULL (kasa ic akisi — acilis devri,
    // sayim-disindaki turlerin fiziksel bacagi) veya 'Nakit'. Kart ve
    // Banka beklenen disinda ayri net toplam dondurulur. SayimFarki
    // hicbir kovaya girmez (§2.2 — cift sayim engeli); ters satirlari
    // ters yon tasidigi icin orijinalini net olarak cikarir.
    public async Task<BeklenenKasaSonucu> BeklenenKasaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        await using var komut = new NpgsqlCommand(
            "SELECT " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' " +
            "AND (odeme_turu IS NULL OR odeme_turu = 'Nakit') " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0), " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' AND odeme_turu = 'Kart' " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0), " +
            "COALESCE(SUM(CASE WHEN turu <> 'SayimFarki' AND odeme_turu = 'Banka' " +
            "THEN CASE WHEN yon = 'Giris' THEN tutar ELSE -tutar END END), 0) " +
            "FROM tup.kasa_hareket " +
            "WHERE isletme_id = @i AND kasa_id = @k AND is_gunu = @g",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        komut.Parameters.AddWithValue("@g", isGunu);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        await okuyucu.ReadAsync(iptal);
        return new BeklenenKasaSonucu(
            okuyucu.GetDecimal(0), okuyucu.GetDecimal(1), okuyucu.GetDecimal(2));
    }

    // §2.6 adim 1-2: (kasa, is_gunu) claim'i atomik insert ile alinir;
    // beklenen snapshot + fark + baslangic durumu tek kayitta yazilir.
    // Kilit sirasi: once kasa (hareket yazim yollari ayni kilidi tutar),
    // sonra gun_sonu — GunKapat/FarkOnayla ile ayni sira, cikisan tarafta
    // deadlock riski yok.
    public async Task<GunSonuSonucu> SayimYazAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        decimal sayilanTutar,
        Guid sayimYapanKullaniciId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        await KasaKilitleVeDogrulaAsync(baglanti, islem, isletmeId, kasaId, iptal);
        var farkOnayiZorunlu = await FarkOnayiZorunluMuAsync(
            baglanti, islem, isletmeId, iptal);
        var beklenen = await BeklenenKasaAsync(
            baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        var simdi = DateTimeOffset.UtcNow;
        var kayit = GunSonu.SayimKaydiOlustur(
            isletmeId, kasaId, isGunu, sayilanTutar, beklenen.BeklenenNakit,
            sayimYapanKullaniciId, farkOnayiZorunlu, simdi);

        await using var komut = new NpgsqlCommand(
            "INSERT INTO tup.gun_sonu (id, isletme_id, kasa_id, is_gunu, " +
            "sayilan_tutar, beklenen_tutar, fark, durum, " +
            "sayim_yapan_kullanici_id, olusturma_zamani) " +
            "VALUES (@id, @i, @k, @g, @s, @b, @f, @d, @u, @z) " +
            "ON CONFLICT (isletme_id, kasa_id, is_gunu) DO NOTHING",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@id", kayit.Id);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        komut.Parameters.AddWithValue("@g", isGunu);
        komut.Parameters.AddWithValue("@s", sayilanTutar);
        komut.Parameters.AddWithValue("@b", beklenen.BeklenenNakit);
        komut.Parameters.AddWithValue("@f", kayit.Fark);
        komut.Parameters.AddWithValue("@d", kayit.Durum.ToString());
        komut.Parameters.AddWithValue("@u", sayimYapanKullaniciId);
        komut.Parameters.AddWithValue("@z", simdi);
        var yazilan = await komut.ExecuteNonQueryAsync(iptal);

        if (yazilan > 0)
        {
            if (kayit.Fark != 0m)
            {
                await FarkOlayiYazAsync(baglanti, islem, isletmeId, kayit.Id, simdi, iptal);
            }

            return new GunSonuSonucu(
                kayit.Id, kasaId, isGunu, sayilanTutar, beklenen.BeklenenNakit,
                beklenen.KartToplami, beklenen.BankaToplami, kayit.Fark,
                kayit.Durum.ToString());
        }

        // Claim yarisi kaybedeni veya tekrar cagri: sahiplenen kaydi
        // karsilastir. Ayni sayilan replay'dir; farkli sayilan kapali
        // kayitta GUN_KAPALI, acikta idempotency conflict.
        var mevcut = await GunSonuKilitleAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        if (mevcut!.SayilanTutar != sayilanTutar)
        {
            throw new InvalidOperationException(
                mevcut.Durum == "Kapali"
                    ? "GUN_KAPALI: kapali gun sonu kaydinin sayimi degismez."
                    : "GUN_SONU_IDEMPOTENCY_CONFLICT: ayni kasa+gun icin farkli sayilan tutar geldi.");
        }

        return await SonucUretAsync(
            baglanti, islem, mevcut, isletmeId, kasaId, isGunu, iptal);
    }

    // TBP-185: yalniz claim'i kazanan sayim yazar; olay sayimla birlikte
    // commit veya rollback olur. Tutar tasinmaz (ADR-014 ortak metadata).
    private static async Task FarkOlayiYazAsync(
        DbConnection baglanti,
        DbTransaction islem,
        Guid isletmeId,
        Guid gunSonuId,
        DateTimeOffset simdi,
        CancellationToken iptal)
    {
        var messageId = Guid.CreateVersion7();
        await using var komut = new NpgsqlCommand(
            "INSERT INTO tup.gun_sonu_olay (message_id, isletme_id, olay_adi, " +
            "schema_revision, correlation_id, causation_id, kaynak_id, " +
            "kaynak_version, olustugu_zaman) " +
            "VALUES (@m, @i, 'DayCloseDifferenceDetected', 1, @c, @n, @k, 1, @z)",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("@m", messageId);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue(
            "@c", Activity.Current?.TraceId.ToString() ?? messageId.ToString());
        komut.Parameters.AddWithValue("@n", $"gun-sonu-sayim:{gunSonuId}");
        komut.Parameters.AddWithValue("@k", gunSonuId);
        komut.Parameters.AddWithValue("@z", simdi);
        await komut.ExecuteNonQueryAsync(iptal);
    }

    // §2.6 adim 2-3: Acik kayd uzerinden tek adimli kapanis. Fark
    // onayi bekleyen kayit GunKapat ile atlanamaz.
    public async Task<GunSonuSonucu> GunKapatAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        Guid kapanisiYapanKullaniciId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        await KasaKilitleVeDogrulaAsync(baglanti, islem, isletmeId, kasaId, iptal);
        var mevcut = await GunSonuKilitleAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        if (mevcut is null)
        {
            throw new InvalidOperationException(
                "GUN_SONU_YOK: sayim yapilmadan gun kapatilamaz.");
        }

        if (mevcut.Durum == "Kapali")
        {
            return await SonucUretAsync(
                baglanti, islem, mevcut, isletmeId, kasaId, isGunu, iptal);
        }

        if (mevcut.Durum == "FarkOnayiBekliyor")
        {
            throw new InvalidOperationException(
                "GUN_SONU_ONAY_GEREKLI: farkli yetki ile FarkOnayla cagrilmadan gun kapatilamaz.");
        }

        await KapanisUygulaAsync(
            baglanti, islem, mevcut, isletmeId, kasaId, isGunu,
            kapanisiYapanKullaniciId, farkOnayKullaniciId: null, iptal);
        var guncel = await GunSonuKilitleAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        return await SonucUretAsync(
            baglanti, islem, guncel!, isletmeId, kasaId, isGunu, iptal);
    }

    // §2.6 adim 2-3 + §4: FarkOnayiBekliyor -> Kapali; onay sayimcidan
    // farkli kullanici ister.
    public async Task<GunSonuSonucu> FarkOnaylaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        Guid onaylayanKullaniciId,
        CancellationToken iptal = default)
    {
        ArgumentNullException.ThrowIfNull(baglanti);
        ArgumentNullException.ThrowIfNull(islem);
        await KasaKilitleVeDogrulaAsync(baglanti, islem, isletmeId, kasaId, iptal);
        var mevcut = await GunSonuKilitleAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        if (mevcut is null)
        {
            throw new InvalidOperationException(
                "GUN_SONU_YOK: sayim kaydi olmadan fark onaylanamaz.");
        }

        if (mevcut.Durum == "Kapali")
        {
            return await SonucUretAsync(
                baglanti, islem, mevcut, isletmeId, kasaId, isGunu, iptal);
        }

        if (mevcut.Durum != "FarkOnayiBekliyor")
        {
            throw new InvalidOperationException(
                $"GUN_SONU_DURUM: fark onayi yalniz FarkOnayiBekliyor kayitta yapilir " +
                $"(currentState={mevcut.Durum}).");
        }

        if (onaylayanKullaniciId == Guid.Empty ||
            onaylayanKullaniciId == mevcut.SayimYapanKullaniciId)
        {
            throw new InvalidOperationException(
                "FARK_ONAY_YETKI: fark onayi sayimi yapandan farkli kullanici gerektirir.");
        }

        await KapanisUygulaAsync(
            baglanti, islem, mevcut, isletmeId, kasaId, isGunu,
            onaylayanKullaniciId, onaylayanKullaniciId, iptal);
        var guncel = await GunSonuKilitleAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        return await SonucUretAsync(
            baglanti, islem, guncel!, isletmeId, kasaId, isGunu, iptal);
    }

    // Kapanis sirasi (§2.6 adim 3): fark SayimFarki hareketi deftere,
    // acik vardiya Kapali'ya, son olarak durum Kapali'ya yazilir —
    // vardiya_kilit ve gunsonu_kilit trigger'lari bu sirayi kabul eder.
    // 'gun-sonu-fark:{kasaId}:{isGunu}' turetilmis anahtardir; kapanis
    // tekrarinda kayit zaten Kapali oldugundan ikinci etki olusmaz.
    private static async Task KapanisUygulaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        GunSonuSatiri kayit,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        Guid kapanisiYapanKullaniciId,
        Guid? farkOnayKullaniciId,
        CancellationToken iptal)
    {
        var simdi = DateTimeOffset.UtcNow;

        if (kayit.Fark != 0)
        {
            await using var farkKomut = new NpgsqlCommand(
                "INSERT INTO tup.kasa_hareket (id, isletme_id, kasa_id, vardiya_id, " +
                "yon, tutar, turu, aciklama, idempotency_key, is_gunu, kayit_zamani) " +
                "VALUES (@id, @i, @k, NULL, @y, @t, 'SayimFarki', @a, @e, @g, @z) " +
                "ON CONFLICT DO NOTHING",
                (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
            farkKomut.Parameters.AddWithValue("@id", Guid.CreateVersion7());
            farkKomut.Parameters.AddWithValue("@i", isletmeId);
            farkKomut.Parameters.AddWithValue("@k", kasaId);
            farkKomut.Parameters.AddWithValue("@y", kayit.Fark > 0 ? "Giris" : "Cikis");
            farkKomut.Parameters.AddWithValue("@t", Math.Abs(kayit.Fark));
            farkKomut.Parameters.AddWithValue("@a", "Gun sonu sayim farki");
            farkKomut.Parameters.AddWithValue(
                "@e", $"gun-sonu-fark:{kasaId}:{isGunu:yyyy-MM-dd}");
            farkKomut.Parameters.AddWithValue("@g", isGunu);
            farkKomut.Parameters.AddWithValue("@z", simdi);
            await farkKomut.ExecuteNonQueryAsync(iptal);
        }

        // Acik vardiya (varsa) ayni tx'te kapanir — yalniz kapanan
        // (kasa, is_gunu)'ne ait olani; vardiyanin gunu acilis_zamani'nin
        // Istanbul tarihidir (KasaHareket.IsGunuTuret ile ayni dilim),
        // baska gunun acik vardiyasi kapatilmaz. Kapanis beklenen tutari
        // vardiya-kapsamli fiziksel nakit toplami — VardiyaKapat
        // hesabiyla birebir ayni filtre.
        await using var vardiyaKomut = new NpgsqlCommand(
            "UPDATE tup.vardiya SET durum = 'Kapali', kapanis_zamani = @z, " +
            "kapatan_kullanici_id = @u, kapanis_beklenen_tutari = ( " +
            "SELECT COALESCE(SUM(CASE WHEN kh.yon = 'Giris' THEN kh.tutar ELSE -kh.tutar END), 0) " +
            "FROM tup.kasa_hareket kh " +
            "WHERE kh.isletme_id = tup.vardiya.isletme_id AND kh.kasa_id = tup.vardiya.kasa_id " +
            "AND kh.vardiya_id = tup.vardiya.id AND kh.turu <> 'SayimFarki' " +
            "AND (kh.odeme_turu IS NULL OR kh.odeme_turu = 'Nakit')) " +
            "WHERE isletme_id = @i AND kasa_id = @k AND durum = 'Acik' " +
            "AND (acilis_zamani AT TIME ZONE 'Europe/Istanbul')::date = @g",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        vardiyaKomut.Parameters.AddWithValue("@i", isletmeId);
        vardiyaKomut.Parameters.AddWithValue("@k", kasaId);
        vardiyaKomut.Parameters.AddWithValue("@z", simdi);
        vardiyaKomut.Parameters.AddWithValue("@u", kapanisiYapanKullaniciId);
        vardiyaKomut.Parameters.AddWithValue("@g", isGunu);
        await vardiyaKomut.ExecuteNonQueryAsync(iptal);

        await using var kapatKomut = new NpgsqlCommand(
            farkOnayKullaniciId.HasValue
                ? "UPDATE tup.gun_sonu SET durum = 'Kapali', " +
                  "fark_onay_kullanici_id = @o, fark_onay_zamani = @z WHERE id = @id"
                : "UPDATE tup.gun_sonu SET durum = 'Kapali' WHERE id = @id",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        kapatKomut.Parameters.AddWithValue("@id", kayit.Id);
        if (farkOnayKullaniciId.HasValue)
        {
            kapatKomut.Parameters.AddWithValue("@o", farkOnayKullaniciId.Value);
            kapatKomut.Parameters.AddWithValue("@z", simdi);
        }

        await kapatKomut.ExecuteNonQueryAsync(iptal);
    }

    // Kasa satirini FOR UPDATE kilitler ve durumunu dogrular — hareket
    // yazan tum yollar ayni kilidi tuttugu icin sayim/kapanis hesabi
    // yeni hareketle yarismaz.
    private static async Task KasaKilitleVeDogrulaAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        CancellationToken iptal)
    {
        ArgumentNullException.ThrowIfNull(baglanti);

        await using var komut = new NpgsqlCommand(
            "SELECT durum FROM tup.kasa " +
            "WHERE isletme_id = @i AND id = @k FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        var durum = (string?)await komut.ExecuteScalarAsync(iptal);
        if (durum is null)
        {
            throw new InvalidOperationException($"KASA_YOK: kasa bulunamadi ({kasaId}).");
        }

        if (durum != "Aktif")
        {
            throw new InvalidOperationException(
                $"KASA_UYGUNSUZ: kasa aktif degil (currentState={durum}).");
        }
    }

    // Fail-closed politika okuma: ayar satiri yoksa sayim yazimi
    // reddedilir (P09/P10 kalibi — kisitli varsayilan).
    private static async Task<bool> FarkOnayiZorunluMuAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT gun_sonu_fark_onayi_zorunlu FROM tup.isletme_operasyon_ayarlari " +
            "WHERE isletme_id = @i",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        var deger = await komut.ExecuteScalarAsync(iptal);
        if (deger is null)
        {
            throw new InvalidOperationException(
                "GUN_SONU_YETKI: isletme operasyon ayarlari kaydi yok — sayim politikasi cozulemez.");
        }

        return (bool)deger;
    }

    private static async Task<GunSonuSatiri?> GunSonuKilitleAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT id, sayilan_tutar, beklenen_tutar, fark, durum, " +
            "sayim_yapan_kullanici_id FROM tup.gun_sonu " +
            "WHERE isletme_id = @i AND kasa_id = @k AND is_gunu = @g FOR UPDATE",
            (NpgsqlConnection)baglanti, (NpgsqlTransaction?)islem);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@k", kasaId);
        komut.Parameters.AddWithValue("@g", isGunu);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            return null;
        }

        return new GunSonuSatiri(
            okuyucu.GetGuid(0), okuyucu.GetDecimal(1), okuyucu.GetDecimal(2),
            okuyucu.GetDecimal(3), okuyucu.GetString(4), okuyucu.GetGuid(5));
    }

    private async Task<GunSonuSonucu> SonucUretAsync(
        DbConnection baglanti,
        DbTransaction? islem,
        GunSonuSatiri kayit,
        Guid isletmeId,
        Guid kasaId,
        DateOnly isGunu,
        CancellationToken iptal)
    {
        var beklenen = await BeklenenKasaAsync(baglanti, islem, isletmeId, kasaId, isGunu, iptal);
        return new GunSonuSonucu(
            kayit.Id, kasaId, isGunu, kayit.SayilanTutar, kayit.BeklenenTutar,
            beklenen.KartToplami, beklenen.BankaToplami, kayit.Fark,
            kayit.Durum);
    }

    private sealed record GunSonuSatiri(
        Guid Id,
        decimal SayilanTutar,
        decimal BeklenenTutar,
        decimal Fark,
        string Durum,
        Guid SayimYapanKullaniciId);
}
