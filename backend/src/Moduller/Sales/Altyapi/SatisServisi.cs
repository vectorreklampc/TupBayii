using System.Data.Common;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Sozlesmeler;
using TupBayiProje.Moduller.Cylinders.Sozlesmeler;
using TupBayiProje.Moduller.Inventory.Sozlesmeler;
using TupBayiProje.Moduller.Sales.Domain;
using TupBayiProje.Moduller.TenantOperations.Sozlesmeler;

namespace TupBayiProje.Moduller.Sales.Altyapi;

// SOT-SAL-001 / Satis-POS sozlesmesi 2.3-2.6 (TBP-119): satis
// tamamlamanin atomik orchestration'i. Tum sahip yazilari (satis
// aggregate'i, SAT belge numarasi, stok teslim hareketleri) ayni
// NpgsqlConnection + NpgsqlTransaction'a katilir — kismi commit
// gorunmez; bir adim duserse hepsi rollback olur. Idempotency anahtari
// intent'ten gelir; ayni anahtar + ayni istek ozeti tek mantiksal
// sonuc, farkli ozet kararli conflict uretir (INV-FIN-004). Stok
// hareket anahtarlari 'satis:{satisId}:{kalemSira}' kalibiyla
// deterministiktir — tekrar tamamlama ayni anahtarlari uretir ve
// ux_hareket_anahtar duplicate yazimi veri katmaninda reddeder.
public sealed class SatisServisi(
    SalesTenantVeritabaniBaglami baglam,
    IStokHareketSozlesmesi stok,
    IBelgeNumaraSozlesmesi belgeNumara,
    ICariSatisPostingSozlesmesi cariPosting,
    IMusteriEmanetSozlesmesi emanet,
    IDegisimPolitikasiSozlesmesi degisimPolitikasi)
{
    private readonly SalesTenantVeritabaniBaglami baglam =
        baglam ?? throw new ArgumentNullException(nameof(baglam));

    private readonly IStokHareketSozlesmesi stok =
        stok ?? throw new ArgumentNullException(nameof(stok));

    private readonly IBelgeNumaraSozlesmesi belgeNumara =
        belgeNumara ?? throw new ArgumentNullException(nameof(belgeNumara));

    private readonly ICariSatisPostingSozlesmesi cariPosting =
        cariPosting ?? throw new ArgumentNullException(nameof(cariPosting));

    private readonly IMusteriEmanetSozlesmesi emanet =
        emanet ?? throw new ArgumentNullException(nameof(emanet));

    private readonly IDegisimPolitikasiSozlesmesi degisimPolitikasi =
        degisimPolitikasi ?? throw new ArgumentNullException(nameof(degisimPolitikasi));

    public sealed record SatisKalemiGirdisi(
        Guid TupTuruId,
        int Miktar,
        decimal BirimFiyat,
        int BosIadeMiktari = 0,
        decimal DepozitoBirimTutari = 0m,
        Guid? IadeTupTuruId = null,
        decimal? ListeBirimFiyati = null);

    public sealed record SatisOdemeGirdisi(OdemeTuru Turu, decimal Tutar);

    // Idempotent taslak olusturma — stok/cari etkisi uretmez.
    // indirimTutari satis-duzeyi indirimdir (urun ara toplamini asamaz);
    // fiyatOnayKullaniciId yonetici onayinin kullanici kimligi
    // snapshot'idir — yetki kurali Tamamla'da isletme ayariyla
    // degerlendirilir, burada beyan olarak saklanir.
    public async Task<Satis> TaslakOlusturAsync(
        Guid isletmeId,
        Guid? musteriId,
        IReadOnlyList<SatisKalemiGirdisi> kalemler,
        IReadOnlyList<SatisOdemeGirdisi> odemeler,
        string idempotencyAnahtari,
        DateTimeOffset simdi,
        decimal indirimTutari = 0m,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null,
        CancellationToken iptal = default)
    {
        var istekOzeti = IstekOzetiHesapla(
            musteriId, kalemler, odemeler, indirimTutari, indirimGerekcesi,
            fiyatOnayKullaniciId);
        var mevcut = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
        if (mevcut is not null)
        {
            return ReplayVeyaCakis(mevcut, istekOzeti);
        }

        var satis = Satis.TaslakOlustur(
            isletmeId, musteriId, idempotencyAnahtari, istekOzeti, simdi);
        SatirlariEkle(satis, kalemler, odemeler);
        FiyatAlanlariniYaz(satis, indirimTutari, indirimGerekcesi, fiyatOnayKullaniciId);

        baglam.Satislar.Add(satis);
        try
        {
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (IdempotencyCakismasiMi(hata))
        {
            var sahiplenen = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
            if (sahiplenen is null)
            {
                throw;
            }

            return ReplayVeyaCakis(sahiplenen, istekOzeti);
        }

        return satis;
    }

    // Tek adimli tamamlama (openapi completeSale): taslak satis +
    // sahip cagrilari + Tamamlandi gecisi tek transaction'da.
    public async Task<Satis> TamamlaAsync(
        Guid isletmeId,
        Guid? musteriId,
        IReadOnlyList<SatisKalemiGirdisi> kalemler,
        IReadOnlyList<SatisOdemeGirdisi> odemeler,
        Guid aracLokasyonId,
        Guid musteriLokasyonId,
        string idempotencyAnahtari,
        DateTimeOffset simdi,
        decimal indirimTutari = 0m,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null,
        CancellationToken iptal = default)
    {
        var istekOzeti = IstekOzetiHesapla(
            musteriId, kalemler, odemeler, indirimTutari, indirimGerekcesi,
            fiyatOnayKullaniciId);
        var mevcut = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
        if (mevcut is not null)
        {
            return ReplayVeyaCakis(mevcut, istekOzeti);
        }

        var satis = Satis.TaslakOlustur(
            isletmeId, musteriId, idempotencyAnahtari, istekOzeti, simdi);
        SatirlariEkle(satis, kalemler, odemeler);
        FiyatAlanlariniYaz(satis, indirimTutari, indirimGerekcesi, fiyatOnayKullaniciId);
        baglam.Satislar.Add(satis);

        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        await AcikTutAsync(baglanti, iptal);
        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        try
        {
            await baglam.SaveChangesAsync(iptal);
        }
        catch (DbUpdateException hata) when (IdempotencyCakismasiMi(hata))
        {
            // Anahtari baska bir istek ayni anda claim etti — islem
            // rollback olur; sahiplenen kayit replay/conflict'e gider.
            // Unique-violation yalniz kazanan commit'lediginde gelir,
            // bu yuzden kayit committed gorunur; sorgudan once context'i
            // olu transaction'dan ayir (kayit autocommit okunur).
            await islem.RollbackAsync(CancellationToken.None);
            await baglam.Database.UseTransactionAsync(null, CancellationToken.None);
            var sahiplenen = await IdempotencydenGetirAsync(isletmeId, idempotencyAnahtari, iptal);
            if (sahiplenen is null)
            {
                throw;
            }

            return ReplayVeyaCakis(sahiplenen, istekOzeti);
        }

        try
        {
            await OrchestrasyonuCalistirAsync(
                satis, aracLokasyonId, musteriLokasyonId, baglanti, islem, simdi, iptal);
            await islem.CommitAsync(iptal);
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            throw;
        }

        return satis;
    }

    // Onceden taslak kaydedilmis satisi tamamlar — satis satiri
    // FOR UPDATE kilitlenir (eszamanli ikinci tamamlama denemesi
    // durum kapisinda serilestirilir). Indirim/onay verilirse
    // orchestration'dan once taslaga yazilir (null = taslagin
    // kayitli degerleri korunur).
    public async Task<Satis> TaslagiTamamlaAsync(
        Guid satisId,
        Guid aracLokasyonId,
        Guid musteriLokasyonId,
        DateTimeOffset simdi,
        decimal? indirimTutari = null,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null,
        CancellationToken iptal = default)
    {
        var baglanti = (NpgsqlConnection)baglam.Database.GetDbConnection();
        await AcikTutAsync(baglanti, iptal);
        await using var islem = await baglanti.BeginTransactionAsync(iptal);
        await baglam.Database.UseTransactionAsync(islem, iptal);

        try
        {
            var satis = await baglam.Satislar
                .FromSqlInterpolated(
                    $"SELECT * FROM tup.satis WHERE id = {satisId} FOR UPDATE")
                .Include(s => s.Kalemler)
                .Include(s => s.Odemeler)
                .SingleOrDefaultAsync(iptal)
                ?? throw new InvalidOperationException(
                    "SATIS_YOK: satis kaydi bulunamadi.");

            if (indirimTutari is not null)
            {
                satis.IndirimYaz(indirimTutari.Value, indirimGerekcesi);
            }

            if (fiyatOnayKullaniciId is not null)
            {
                satis.FiyatOnayiYaz(fiyatOnayKullaniciId.Value);
            }

            await OrchestrasyonuCalistirAsync(
                satis, aracLokasyonId, musteriLokasyonId, baglanti, islem, simdi, iptal);
            await islem.CommitAsync(iptal);
            return satis;
        }
        catch
        {
            await islem.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    // SOT-SAL-002 / sozlesme 2.3 adimlari: belge no -> stok teslim
    // hareketleri -> Tamamlandi gecisi. Hepsi verilen conn+tx'e katilir.
    private async Task OrchestrasyonuCalistirAsync(
        Satis satis,
        Guid aracLokasyonId,
        Guid musteriLokasyonId,
        DbConnection baglanti,
        DbTransaction islem,
        DateTimeOffset simdi,
        CancellationToken iptal)
    {
        if (aracLokasyonId == Guid.Empty)
        {
            throw new ArgumentException(
                "Arac lokasyon kimligi bos olamaz.", nameof(aracLokasyonId));
        }

        if (musteriLokasyonId == Guid.Empty)
        {
            throw new ArgumentException(
                "Musteri lokasyon kimligi bos olamaz.", nameof(musteriLokasyonId));
        }

        if (aracLokasyonId == musteriLokasyonId)
        {
            throw new ArgumentException(
                "Arac ve musteri lokasyonlari farkli olmalidir.", nameof(musteriLokasyonId));
        }

        var belgeNo = await belgeNumara.SonrakiSatisNumarasiAsync(
            baglanti, islem, satis.IsletmeId, simdi.Year, iptal);

        // Sozlesme 2.5 / SOT-CYL-002 (TBP-123): bos iade tasiyan her
        // kalemin degisim degerlendirmesi satis tx'i icinde yapilir —
        // dogru kabul listesi bu sorgunun gordugu committed listedir;
        // politika degisimi ileriye donuktur. Ret karari satisi
        // tamamlanamaz yapar (SATIS_DEGISIM); izin karari (marka +
        // kapasite + sonuc) satira snapshot yazilir.
        foreach (var kalem in satis.Kalemler.Where(kalem => kalem.BosIadeMiktari > 0))
        {
            var karar = await degisimPolitikasi.DegerlendirAsync(
                baglanti,
                islem,
                satis.IsletmeId,
                kalem.EtkinIadeTupTuruId,
                kalem.TupTuruId,
                iptal);
            if (!karar.Izin)
            {
                throw new InvalidOperationException(
                    $"SATIS_DEGISIM: {karar.Gerekce}");
            }

            satis.DegisimKarariYaz(
                kalem.Sira,
                karar.IadeMarka,
                karar.IadeKapasiteKg,
                karar.AyniTur ? DegisimIzinSonucu.ImplicitIzin : DegisimIzinSonucu.KabulIzin);
        }

        // Sozlesme 4 / TBP-124: fiyat yetki kurali — isletme ayarlari
        // ayni tx icinde okunur (degerlendirme anindaki committed deger
        // gecerlidir; satir yoksa kisitli varsayilanlar uygulanir).
        // indirim>0 veya liste fiyatindan sapmis kalem varken onaysiz
        // satis tamamlanamaz; onaylayan kullanici kimligi satisa
        // snapshot yazilir, rol dogrulamasi TBP-78 rol modeline defer.
        var ayarlar = await IsletmeAyarlariOkuAsync(baglanti, islem, satis.IsletmeId, iptal);
        if (ayarlar.FiyatDegisikligiOnayZorunlu &&
            satis.FiyatYetkiGerekliMi &&
            satis.FiyatOnayKullaniciId is null)
        {
            throw new InvalidOperationException(
                "SATIS_FIYAT_YETKI: fiyat degisikligi veya indirim icin yonetici onayi gereklidir.");
        }

        // Karar/onay/indirim snapshot'i durum gecisinden once
        // veritabanina yazilir — satis_kilit_engelle Tamamlandi
        // kontrolunde satirlarin son halini gormeli; atomiklik ayni tx
        // icinde korunur. Degisiklik yoksa SaveChanges no-op'tur.
        await baglam.SaveChangesAsync(iptal);

        // Durum kapisini hareket yazimindan once zorla — iptal/terminal
        // satista deftere tek hareket dusmez (erken kapi, TBP-110 dersi).
        satis.Tamamla(belgeNo, simdi);

        foreach (var kalem in satis.Kalemler.OrderBy(kalem => kalem.Sira))
        {
            await stok.TeslimYazAsync(
                baglanti,
                islem,
                satis.IsletmeId,
                kalem.TupTuruId,
                aracLokasyonId,
                musteriLokasyonId,
                kalem.Miktar,
                $"satis:{satis.Id}:{kalem.Sira}",
                iptal);

            // Sozlesme 2.3 adim 2: bos iade varsa MusteridenBosAlim —
            // musteri Dolu emaneti duser, araca Bos girer; parasal etki
            // uretmez. Hareket iade edilen tupun gercek turunde yazilir
            // — capraz-tur degisimde satis turunden farklidir.
            if (kalem.BosIadeMiktari > 0)
            {
                await stok.BosIadeYazAsync(
                    baglanti,
                    islem,
                    satis.IsletmeId,
                    kalem.EtkinIadeTupTuruId,
                    musteriLokasyonId,
                    aracLokasyonId,
                    kalem.BosIadeMiktari,
                    $"satis:{satis.Id}:{kalem.Sira}:iade",
                    iptal);
            }
        }

        // Sozlesme 2.3 adim 3 / 2.4: cari posting Accounting contract'i
        // uzerinden ayni tx'e yazilir — brut borc (genel toplam) +
        // tahsilatlar (Nakit/Kart/Banka satirlari); Cari satiri ayri
        // tahsilat uretmez. Musterisiz satista cari hesap yoktur,
        // posting atlanir. Limit politikasi Tenant Operations'in
        // ayarindan AYNI tx icinde okunur (degerlendirme anindaki
        // committed deger gecerlidir); ayar satiri yoksa kisitli
        // varsayilan (onay zorunlu) uygulanir — fail-closed.
        if (satis.MusteriId is not null)
        {
            var tahsilatlar = satis.Odemeler
                .Where(odeme => odeme.Turu != OdemeTuru.Cari)
                .Select(odeme => new CariTahsilatSatiri(odeme.Sira, odeme.Tutar))
                .ToList();
            await cariPosting.SatisPostingYazAsync(
                baglanti,
                islem,
                satis.IsletmeId,
                satis.MusteriId.Value,
                satis.Id,
                belgeNo,
                satis.GenelToplam,
                tahsilatlar,
                ayarlar.KrediLimitAsimiOnayZorunlu,
                simdi,
                iptal);

            // Sozlesme 2.3 adim 4 / SOT-CYL-003: musteri-tup emanet
            // iliskisi Cylinders contract'iyla ayni tx'te islenir —
            // Aktif emanet garanti edilir, depozito sarti kalemin
            // snapshot'i olarak son anlasmaya islenir (depozitosuz
            // satirda iliski kaydi yine acilir). Cari adiminin
            // musteri advisory lock'i bu yazimlari zaten
            // serilestirir; contract'in kendi kilidi de korur.
            foreach (var kalem in satis.Kalemler)
            {
                await emanet.EmanetIsleAsync(
                    baglanti,
                    islem,
                    satis.IsletmeId,
                    satis.MusteriId.Value,
                    kalem.TupTuruId,
                    kalem.DepozitoBirimTutari,
                    simdi,
                    iptal);
            }
        }

        await baglam.SaveChangesAsync(iptal);
    }

    // Tenant Operations'in isletme politikalarini cagiranin tx'i
    // icinde tek sorguda okur — modul sinirinda yalniz okuma; ayar
    // satiri yoksa kisitli varsayilanlar (ikisi de zorunlu) doner
    // — fail-closed.
    private sealed record IsletmeAyarlari(
        bool KrediLimitAsimiOnayZorunlu, bool FiyatDegisikligiOnayZorunlu);

    private static async Task<IsletmeAyarlari> IsletmeAyarlariOkuAsync(
        DbConnection baglanti, DbTransaction islem, Guid isletmeId, CancellationToken iptal)
    {
        await using var komut = new NpgsqlCommand(
            "SELECT kredi_limit_asimi_yonetici_onayi_zorunlu, " +
            "fiyat_degisikligi_yonetici_onayi_zorunlu " +
            "FROM tup.isletme_operasyon_ayarlari WHERE isletme_id = @isletme",
            (NpgsqlConnection)baglanti,
            (NpgsqlTransaction)islem);
        komut.Parameters.AddWithValue("isletme", isletmeId);
        await using var okuyucu = await komut.ExecuteReaderAsync(iptal);
        if (!await okuyucu.ReadAsync(iptal))
        {
            return new IsletmeAyarlari(true, true);
        }

        return new IsletmeAyarlari(okuyucu.GetBoolean(0), okuyucu.GetBoolean(1));
    }

    private static void SatirlariEkle(
        Satis satis,
        IReadOnlyList<SatisKalemiGirdisi> kalemler,
        IReadOnlyList<SatisOdemeGirdisi> odemeler)
    {
        ArgumentNullException.ThrowIfNull(kalemler);
        ArgumentNullException.ThrowIfNull(odemeler);
        foreach (var kalem in kalemler)
        {
            satis.KalemEkle(
                kalem.TupTuruId,
                kalem.Miktar,
                kalem.BosIadeMiktari,
                kalem.BirimFiyat,
                kalem.DepozitoBirimTutari,
                kalem.IadeTupTuruId,
                kalem.ListeBirimFiyati);
        }

        foreach (var odeme in odemeler)
        {
            satis.OdemeEkle(odeme.Turu, odeme.Tutar);
        }
    }

    private static void FiyatAlanlariniYaz(
        Satis satis, decimal indirimTutari, string? indirimGerekcesi, Guid? onayKullaniciId)
    {
        satis.IndirimYaz(indirimTutari, indirimGerekcesi);
        if (onayKullaniciId is not null)
        {
            satis.FiyatOnayiYaz(onayKullaniciId.Value);
        }
    }

    private async Task<Satis?> IdempotencydenGetirAsync(
        Guid isletmeId, string idempotencyAnahtari, CancellationToken iptal)
    {
        var anahtar = (idempotencyAnahtari ?? string.Empty).Trim();
        if (anahtar.Length is 0)
        {
            throw new ArgumentException(
                "Idempotency anahtari intent'ten gelmelidir.", nameof(idempotencyAnahtari));
        }

        return await baglam.Satislar
            .Include(satis => satis.Kalemler)
            .Include(satis => satis.Odemeler)
            .SingleOrDefaultAsync(
                satis => satis.IsletmeId == isletmeId && satis.IdempotencyAnahtari == anahtar,
                iptal);
    }

    private static Satis ReplayVeyaCakis(Satis mevcut, string istekOzeti)
    {
        // Ayni anahtar + ayni payload tek mantiksal sonuc — mevcut
        // kayit replay edilir; farkli payload kararli conflict.
        return mevcut.IstekOzeti == istekOzeti
            ? mevcut
            : throw new InvalidOperationException(
                "SATIS_IDEMPOTENCY_CONFLICT: ayni anahtar farkli istekle tekrarlandi.");
    }

    private static bool IdempotencyCakismasiMi(DbUpdateException hata) =>
        hata.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        (pg.ConstraintName?.Contains("ux_satis_idempotency") == true ||
         pg.Message.Contains("ux_satis_idempotency"));

    private static string IstekOzetiHesapla(
        Guid? musteriId,
        IReadOnlyList<SatisKalemiGirdisi> kalemler,
        IReadOnlyList<SatisOdemeGirdisi> odemeler,
        decimal indirimTutari = 0m,
        string? indirimGerekcesi = null,
        Guid? fiyatOnayKullaniciId = null)
    {
        ArgumentNullException.ThrowIfNull(kalemler);
        ArgumentNullException.ThrowIfNull(odemeler);
        // Ozet sunucu kulturunden bagimsiz olmali — decimal'lar
        // invariant formatlanir (tr-TR'de '980,50' sahte conflict
        // uretirdi).
        var duz = new StringBuilder();
        duz.Append(musteriId?.ToString("D") ?? "-");
        foreach (var kalem in kalemler)
        {
            duz.Append('|').Append(kalem.TupTuruId.ToString("D"))
                .Append(':').Append(kalem.Miktar)
                .Append(':').Append(kalem.BosIadeMiktari)
                .Append(':').Append(kalem.BirimFiyat.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(kalem.DepozitoBirimTutari.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(kalem.IadeTupTuruId?.ToString("D") ?? "-")
                .Append(':').Append(kalem.ListeBirimFiyati?.ToString(CultureInfo.InvariantCulture) ?? "-");
        }

        duz.Append("||");
        foreach (var odeme in odemeler)
        {
            duz.Append('|').Append(odeme.Turu)
                .Append(':').Append(odeme.Tutar.ToString(CultureInfo.InvariantCulture));
        }

        duz.Append("||")
            .Append(indirimTutari.ToString(CultureInfo.InvariantCulture))
            .Append(':').Append((indirimGerekcesi ?? string.Empty).Trim())
            .Append(':').Append(fiyatOnayKullaniciId?.ToString("D") ?? "-");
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
