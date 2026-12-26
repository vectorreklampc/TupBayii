using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Accounting.Altyapi;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Cylinders.Altyapi;
using TupBayiProje.Moduller.Delivery.Altyapi;
using TupBayiProje.Moduller.Fleet.Altyapi;
using TupBayiProje.Moduller.Inventory.Altyapi;
using TupBayiProje.Moduller.Notifications.Altyapi;
using TupBayiProje.Moduller.Orders.Altyapi;
using TupBayiProje.Moduller.Pricing.Altyapi;
using TupBayiProje.Moduller.Sales.Altyapi;
using TupBayiProje.Moduller.Sync.Altyapi;
using TupBayiProje.Moduller.Notifications.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-185 (2/2) / SOT-NOT-001 + sozlesme 5.2-5.4: bildirim motoru —
// migration tablolari kurar; isleyici outbox'tan tek bildirim uretir,
// replay ikinci kayit yazmaz, bounded retry tukenince Karantina,
// bilinmeyen olay dogrudan Karantina.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class BildirimVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
        .. PricingMigrationAdimlari.Adimlar,
        .. AccountingMigrationAdimlari.Adimlar,
        .. CylindersMigrationAdimlari.Adimlar,
        .. InventoryMigrationAdimlari.Adimlar,
        .. SalesMigrationAdimlari.Adimlar,
        .. FleetMigrationAdimlari.Adimlar,
        .. DeliveryMigrationAdimlari.Adimlar,
        .. OrdersMigrationAdimlari.Adimlar,
        .. SyncMigrationAdimlari.Adimlar,
        .. NotificationsMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_BildirimSurumu_UcTabloyuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, NotificationsMigrationAdimlari.BildirimAltyapisiSurumu);

        Assert.True(await TabloVarMiAsync(dize, "bildirim"));
        Assert.True(await TabloVarMiAsync(dize, "bildirim_tuketim"));
        Assert.True(await TabloVarMiAsync(dize, "bildirim_durum_gecmisi"));
    }

    [Fact]
    public async Task DurumGecmisi_DogrudanYazimVeSilme_Reddedilir()
    {
        var (dize, tenantBaglami, _) = await HazirlikAsync();
        var bildirim = await BildirimEkleAsync(dize, tenantBaglami);
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();

        foreach (var sql in new[]
        {
            "UPDATE tup.bildirim_durum_gecmisi SET sonraki = 'Okundu'",
            "DELETE FROM tup.bildirim_durum_gecmisi",
            "TRUNCATE tup.bildirim_durum_gecmisi",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var komut = new NpgsqlCommand(sql, baglanti);
                await komut.ExecuteNonQueryAsync();
            });
            Assert.Equal(PostgresErrorCodes.RaiseException, hata.SqlState);
        }
    }

    [Fact]
    public async Task Tarama_TeslimatOlayi_IsletmeBazindaTekBildirimUretir()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        var olayId = await TeslimatOlayiEkleAsync(dize, isletmeId);

        var islenen = await TaramaAsync(dize, tenantBaglami);

        Assert.Equal(1, islenen);
        var bildirim = await TekBildirimAsync(dize);
        Assert.Equal(isletmeId, bildirim.IsletmeId);
        Assert.Equal(isletmeId, bildirim.AliciKimligi);
        Assert.Equal(BildirimSablonu.KanalUygulamaIci, bildirim.Kanal);
        Assert.Equal(olayId, bildirim.KaynakOlayId);
        Assert.Equal("DeliveryAttemptFailed", bildirim.OlayAdi);
        Assert.Equal(BildirimDurumu.Iletildi, bildirim.Durum);
        Assert.Equal(BildirimKullaniciDurumu.Okunmadi, bildirim.KullaniciDurumu);
        Assert.Equal("Islendi", await TuketimDurumuAsync(dize, olayId));
        // Planlandi->Gonderiliyor->Iletildi kenarlari gecmiste.
        var gecmis = await GecmisSayisiAsync(dize, bildirim.Id);
        Assert.Equal(2, gecmis);
    }

    [Fact]
    public async Task Tarama_IkinciTur_ReplayIkinciBildirimUretmez()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        await TeslimatOlayiEkleAsync(dize, isletmeId);

        Assert.Equal(1, await TaramaAsync(dize, tenantBaglami));
        Assert.Equal(0, await TaramaAsync(dize, tenantBaglami));

        Assert.Equal(1, await BildirimSayisiAsync(dize));
    }

    [Fact]
    public async Task Tarama_IkiOlayTablosu_SiraylaIsler()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        await TeslimatOlayiEkleAsync(dize, isletmeId);
        await GunSonuOlayiEkleAsync(dize, isletmeId);

        Assert.Equal(2, await TaramaAsync(dize, tenantBaglami));

        var isimler = await BildirimOlaylariAsync(dize);
        Assert.Equal(["DayCloseDifferenceDetected", "DeliveryAttemptFailed"], isimler);
    }

    [Fact]
    public async Task Tarama_BilinmeyenOlay_RetrysizKarantina()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        // Contract'siz olay adi: sablonu yok, kalici hata sayilir.
        var olayId = await OlayEkleAsync(dize, "gun_sonu_olay", "LicenseGraceStarted", isletmeId);

        Assert.Equal(1, await TaramaAsync(dize, tenantBaglami));
        Assert.Equal(0, await TaramaAsync(dize, tenantBaglami));

        Assert.Equal(0, await BildirimSayisiAsync(dize));
        Assert.Equal("Karantina", await TuketimDurumuAsync(dize, olayId));
        Assert.Equal("BILDIRIM_OLAY_BILINMIYOR", await TuketimHatasiAsync(dize, olayId));
    }

    [Fact]
    public async Task Tarama_DedupCakismasi_IslendiVeTekKayit()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        var olayId = await TeslimatOlayiEkleAsync(dize, isletmeId);
        // Bildirim daha once yazilmis ama tuketim kaydi yok (or. isleyici
        // tuketim commit'inden once coktu): ayni dedup anahtariyla ikinci
        // deneme unique ihlali uretir; Islendi yazilir, kayit tek kalir.
        var bildirim = Bildirim.PlanlandiOlustur(
            isletmeId, isletmeId, BildirimSablonu.KanalUygulamaIci, olayId,
            "DeliveryAttemptFailed",
            new BildirimIcerigi("Baslik", "Govde", "/hedef"), Simdi);
        bildirim.GonderimeBasla(Simdi);
        bildirim.IletildiIsaretle(Simdi);
        await using (var baglam = new NotificationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<NotificationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami))
        {
            baglam.Bildirimler.Add(bildirim);
            await baglam.SaveChangesAsync();
        }

        Assert.Equal(1, await TaramaAsync(dize, tenantBaglami));

        Assert.Equal(1, await BildirimSayisiAsync(dize));
        Assert.Equal("Islendi", await TuketimDurumuAsync(dize, olayId));
        // Tekrar tarama Islendi terminal kaydini atlar.
        Assert.Equal(0, await TaramaAsync(dize, tenantBaglami));
    }

    [Fact]
    public async Task EszamanliKullaniciGecisi_EskiyenIstekCakismaAlir()
    {
        var (dize, tenantBaglami, _) = await HazirlikAsync();
        var bildirimId = await BildirimEkleAsync(dize, tenantBaglami);

        var secenekler = new DbContextOptionsBuilder<NotificationsTenantVeritabaniBaglami>()
            .UseNpgsql(dize).Options;
        await using var birinci = new NotificationsTenantVeritabaniBaglami(secenekler, tenantBaglami);
        await using var ikinci = new NotificationsTenantVeritabaniBaglami(secenekler, tenantBaglami);
        var a = await birinci.Bildirimler.SingleAsync(b => b.Id == bildirimId);
        var b = await ikinci.Bildirimler.SingleAsync(x => x.Id == bildirimId);

        // Iki istek ayni Okunmadi kaydini yukledi: birincisi aksiyonu
        // yazar, ikincisinin Okundu gecisi xmin ile reddedilir —
        // AksiyonAlindi sessizce Okundu'ya donemez (Codex P2).
        a.AksiyonAl(Simdi);
        b.OkunduIsaretle(Simdi);
        await birinci.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => ikinci.SaveChangesAsync());
    }

    [Fact]
    public async Task Tarama_LeaseDoluncaTekrarDeneme_DenemTukeninceKarantina()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        var olayId = await TeslimatOlayiEkleAsync(dize, isletmeId);
        // Isleyicinin isleme asamasi her seferinde dussun: sablonsuz degil
        // ama lease'li claim'i elle "yagmurlu gun" senaryosuyla simule
        // ederiz — bilinmeyen surum kalici degil transient sayilsin diye
        // olay satirini gecici olarak saklanamaz yapmayiz; bunun yerine
        // claim'i elle Isleniyor + dolmus lease ile kurup isleyicinin
        // denemesini ve sayaci gozlemleriz.
        var secenekler = new BildirimIsleyiciSecenekleri(AzamiDeneme: 2, KilitSuresi: TimeSpan.FromMinutes(5));
        var isleyici = new BildirimIsleyici(new SabitSaat(Simdi), secenekler);
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();

        // Elle claim: deneme 2, lease dolmus → sonraki tarama 3. denemeyi
        // claim'ler, AzamiDeneme=2 asildigi icin Karantina. kilit_zamani
        // isleyicinin sabit saatinin gerisine kurulur (now() degil —
        // isleyici wall-clock degil TimeProvider okur).
        await SqlAsync(
            baglanti,
            "INSERT INTO tup.bildirim_tuketim (message_id, kaynak_tablo, durum, " +
            "deneme_sayisi, kilit_zamani, olusturma_zamani, guncelleme_zamani) VALUES " +
            $"('{olayId}', 'teslimat_olay', 'Isleniyor', 2, " +
            "'2026-12-25 00:00:00+00'::timestamptz, now(), now())");

        await isleyici.TaramaAsync(baglanti, tenantBaglami);

        Assert.Equal("Karantina", await TuketimDurumuAsync(dize, olayId));
        Assert.Equal("RETRY_TUKENDI", await TuketimHatasiAsync(dize, olayId));
        Assert.Equal(0, await BildirimSayisiAsync(dize));
        // Tekrar tarama claim'i geri getirmez.
        Assert.Equal(0, await isleyici.TaramaAsync(baglanti, tenantBaglami));
    }

    [Fact]
    public async Task Tarama_LeaseDolmusClaim_YenidenSahiplenipIsler()
    {
        var (dize, tenantBaglami, isletmeId) = await HazirlikAsync();
        var olayId = await TeslimatOlayiEkleAsync(dize, isletmeId);
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        // Coken isleyicinin biraktigi claim: deneme 1, lease dolmus.
        await SqlAsync(
            baglanti,
            "INSERT INTO tup.bildirim_tuketim (message_id, kaynak_tablo, durum, " +
            "deneme_sayisi, kilit_zamani, olusturma_zamani, guncelleme_zamani) VALUES " +
            $"('{olayId}', 'teslimat_olay', 'Isleniyor', 1, " +
            "'2026-12-25 00:00:00+00'::timestamptz, now(), now())");

        var isleyici = new BildirimIsleyici(
            new SabitSaat(Simdi), new BildirimIsleyiciSecenekleri(5, TimeSpan.FromMinutes(5)));
        Assert.Equal(1, await isleyici.TaramaAsync(baglanti, tenantBaglami));

        Assert.Equal("Islendi", await TuketimDurumuAsync(dize, olayId));
        var tuketim = await TuketimDenemesiAsync(dize, olayId);
        Assert.Equal(2, tuketim);
        Assert.Equal(1, await BildirimSayisiAsync(dize));
    }

    // ---------------- yardimcilar ----------------

    private sealed class SabitSaat(DateTimeOffset deger) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => deger;
    }

    private async Task<(string dize, DogrulanmisTenantBaglami, Guid isletmeId)> HazirlikAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, NotificationsMigrationAdimlari.BildirimAltyapisiSurumu);

        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        await using var ops = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami);
        var isletme = Isletme.Olustur("Bayii", Simdi);
        ops.Isletmeler.Add(isletme);
        await ops.SaveChangesAsync();
        return (dize, tenantBaglami, isletme.Id);
    }

    private static async Task<int> TaramaAsync(string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        var isleyici = new BildirimIsleyici(
            new SabitSaat(Simdi), new BildirimIsleyiciSecenekleri(5, TimeSpan.FromMinutes(5)));
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        return await isleyici.TaramaAsync(baglanti, tenantBaglami);
    }

    private static async Task<Guid> BildirimEkleAsync(string dize, DogrulanmisTenantBaglami tenantBaglami)
    {
        await using var ops = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami);
        var isletmeId = await ops.Isletmeler.Select(i => i.Id).SingleAsync();
        var bildirim = Bildirim.PlanlandiOlustur(
            isletmeId, isletmeId, BildirimSablonu.KanalUygulamaIci, Guid.CreateVersion7(),
            "DeliveryAttemptFailed",
            new BildirimIcerigi("Baslik", "Govde", "/hedef"), Simdi);
        bildirim.GonderimeBasla(Simdi);
        bildirim.IletildiIsaretle(Simdi);
        await using var baglam = new NotificationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<NotificationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize).Options,
            tenantBaglami);
        baglam.Bildirimler.Add(bildirim);
        await baglam.SaveChangesAsync();
        return bildirim.Id;
    }

    private static async Task<Guid> TeslimatOlayiEkleAsync(string dize, Guid isletmeId) =>
        await OlayEkleAsync(dize, "teslimat_olay", "DeliveryAttemptFailed", isletmeId);

    private static async Task<Guid> GunSonuOlayiEkleAsync(string dize, Guid isletmeId) =>
        await OlayEkleAsync(dize, "gun_sonu_olay", "DayCloseDifferenceDetected", isletmeId);

    private static async Task<Guid> OlayEkleAsync(
        string dize, string tablo, string olayAdi, Guid isletmeId)
    {
        var messageId = Guid.CreateVersion7();
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            $"INSERT INTO tup.{tablo} (message_id, isletme_id, olay_adi, schema_revision, " +
            "correlation_id, causation_id, kaynak_id, kaynak_version, olustugu_zaman) " +
            "VALUES (@m, @i, @o, 1, 'c', 'n', @k, 1, @z)",
            baglanti);
        komut.Parameters.AddWithValue("@m", messageId);
        komut.Parameters.AddWithValue("@i", isletmeId);
        komut.Parameters.AddWithValue("@o", olayAdi);
        komut.Parameters.AddWithValue("@k", Guid.CreateVersion7());
        komut.Parameters.AddWithValue("@z", Simdi);
        await komut.ExecuteNonQueryAsync();
        return messageId;
    }

    private sealed record BildirimSatir(
        Guid Id,
        Guid IsletmeId,
        Guid AliciKimligi,
        string Kanal,
        Guid KaynakOlayId,
        string OlayAdi,
        BildirimDurumu Durum,
        BildirimKullaniciDurumu KullaniciDurumu);

    private static async Task<BildirimSatir> TekBildirimAsync(string dize)
    {
        await using var okuyucu = new NpgsqlConnection(dize);
        await okuyucu.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT id, isletme_id, alici_kimligi, kanal, kaynak_olay_id, olay_adi, " +
            "durum, kullanici_durumu FROM tup.bildirim", okuyucu);
        await using var satir = await komut.ExecuteReaderAsync();
        Assert.True(await satir.ReadAsync());
        return new BildirimSatir(
            satir.GetGuid(0), satir.GetGuid(1), satir.GetGuid(2), satir.GetString(3),
            satir.GetGuid(4), satir.GetString(5),
            Enum.Parse<BildirimDurumu>(satir.GetString(6)),
            Enum.Parse<BildirimKullaniciDurumu>(satir.GetString(7)));
    }

    private static async Task<int> BildirimSayisiAsync(string dize) =>
        await KayitSayisiAsync(dize, "tup.bildirim");

    private static async Task<int> GecmisSayisiAsync(string dize, Guid bildirimId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT count(*) FROM tup.bildirim_durum_gecmisi WHERE bildirim_id = @b", baglanti);
        komut.Parameters.AddWithValue("@b", bildirimId);
        return Convert.ToInt32(await komut.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task<string[]> BildirimOlaylariAsync(string dize)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT olay_adi FROM tup.bildirim ORDER BY olay_adi", baglanti);
        var adlar = new List<string>();
        await using var okuyucu = await komut.ExecuteReaderAsync();
        while (await okuyucu.ReadAsync())
        {
            adlar.Add(okuyucu.GetString(0));
        }

        return [.. adlar];
    }

    private static async Task<string> TuketimDurumuAsync(string dize, Guid messageId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT durum FROM tup.bildirim_tuketim WHERE message_id = @m", baglanti);
        komut.Parameters.AddWithValue("@m", messageId);
        return (string)(await komut.ExecuteScalarAsync())!;
    }

    private static async Task<string?> TuketimHatasiAsync(string dize, Guid messageId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT son_hata FROM tup.bildirim_tuketim WHERE message_id = @m", baglanti);
        komut.Parameters.AddWithValue("@m", messageId);
        return (string?)(await komut.ExecuteScalarAsync());
    }

    private static async Task<int> TuketimDenemesiAsync(string dize, Guid messageId)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT deneme_sayisi FROM tup.bildirim_tuketim WHERE message_id = @m", baglanti);
        komut.Parameters.AddWithValue("@m", messageId);
        return Convert.ToInt32(await komut.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static async Task SqlAsync(NpgsqlConnection baglanti, string sql)
    {
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        await KayitSayisiAsync(
            dize,
            $"information_schema.tables WHERE table_schema = 'tup' AND table_name = '{tablo}'", ham: true) == 1;

    private static async Task<int> KayitSayisiAsync(string dize, string tabloVeyaKosul, bool ham = false)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            ham ? $"SELECT count(*) FROM {tabloVeyaKosul}" : $"SELECT count(*) FROM {tabloVeyaKosul}",
            baglanti);
        return Convert.ToInt32(await komut.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
