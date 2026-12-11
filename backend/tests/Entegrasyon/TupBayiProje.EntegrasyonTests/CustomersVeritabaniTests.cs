using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Customers.Altyapi;
using TupBayiProje.Moduller.Customers.Domain;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-96 / SOT-CUS-001 / ADR-016: Customers'in tup.musteri tablosu Tenant Ops
// kataloguyla ayni tenant DB'ye forward-only eklenir; EF baglami kendi
// DogrulanmisTenantBaglami'siyle kurulur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class CustomersVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 17, 0, 0, TimeSpan.Zero);

    private static readonly IReadOnlyList<TenantMigrationAdimi> TumAdimlar =
    [
        .. TenantOperationsMigrationAdimlari.Adimlar,
        .. CustomersMigrationAdimlari.Adimlar,
    ];

    [Fact]
    public async Task UygulaAsync_MusteriSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriSurumu);

        Assert.True(await TabloVarMiAsync(dize, "musteri"));
        Assert.Equal(7, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_Musteri_TuruVeAlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var musteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Ticari, "Kara Market", "0312 555 44 33", "1234567890", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Musteriler.Add(musteri);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.Musteriler.AsNoTracking().SingleAsync(m => m.Id == musteri.Id);
        Assert.Equal(MusteriTuru.Ticari, okunan.Turu);
        Assert.Equal("Kara Market", okunan.Ad);
        Assert.Equal(
            "Ticari",
            await TekDegerSorAsync(dize, $"SELECT turu FROM tup.musteri WHERE id = '{musteri.Id}'"));
    }

    [Fact]
    public async Task Baglam_GecersizMusteriTuru_DbKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'BilinmeyenTur', 'Ad', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_OlmayanIsletmeyeMusteri_FkKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        await IsletmeKurAsync(dize, tenantBaglami);

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', 'Bireysel', 'Ad', now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task UygulaAsync_AdresSurumu_TablosunuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriAdresSurumu);

        Assert.True(await TabloVarMiAsync(dize, "musteri_adresi"));
        Assert.Equal(8, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_MusteriAdresi_AlanlariylaKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        var adres = MusteriAdresi.Olustur(
            isletme.Id, musteri.Id, "Merkez", "Merkez Mah.",
            "Ataturk Cad. No:25 D:3", "Pendik", "Istanbul", "Kapida birakin", true, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriAdresleri.Add(adres);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.MusteriAdresleri.AsNoTracking().SingleAsync(a => a.Id == adres.Id);
        Assert.Equal(musteri.Id, okunan.MusteriId);
        Assert.Equal("Pendik", okunan.Ilce);
        Assert.True(okunan.BirincilMi);
    }

    [Fact]
    public async Task Baglam_IkinciAktifBirincilAdres_UniqueKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.MusteriAdresleri.Add(MusteriAdresi.Olustur(
                isletme.Id, musteri.Id, "Merkez", null, "Adres 1", null, null, null, true, Simdi));
            await baglam.SaveChangesAsync();
        }

        // ux_adres_musteri_birincil: ayni musterinin tek aktif birincil adresi.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_adresi (id, isletme_id, musteri_id, baslik, adres_satiri, birincil_mi, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{musteri.Id}', 'Depo', 'Adres 2', true, now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_BaskaIsletmeninMusterisineAdres_FkKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        // Bilesik FK: (rastgele isletme_id, gercek musteri_id) eslesmez.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri_adresi (id, isletme_id, musteri_id, baslik, adres_satiri, birincil_mi, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', '{musteri.Id}', 'Depo', 'Adres', false, now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task UygulaAsync_TelefonSurumu_KisitlariVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriTelefonSurumu);

        Assert.Equal(9, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_VersiyonSurumu_KolonuVeGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);

        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriVersiyonSurumu);

        Assert.Equal(11, await KayitSayisiAsync(dize, $"tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_TelefonSurumu_EskiBicimliVeTekrarliKayitlariGecirir()
    {
        // Adim oncesi yazilmis eski bicimli/tekrarli telefonlar kisitlari
        // kurdurmaz: once kanoniklestirme, sonra duplicate cozumu calisir.
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TumAdimlar);
        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriAdresSurumu);

        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var eski = Guid.CreateVersion7();
        var tekrar = Guid.CreateVersion7();
        var gecersiz = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.musteri (id, isletme_id, turu, ad, telefon, olusturma_zamani, guncelleme_zamani) VALUES " +
            $"('{eski}', '{isletme.Id}', 'Bireysel', 'Eski', '0532 123 45 67', now(), now()), " +
            $"('{tekrar}', '{isletme.Id}', 'Bireysel', 'Tekrar', '0532-123-45-67', now() + interval '1 minute', now()), " +
            $"('{gecersiz}', '{isletme.Id}', 'Bireysel', 'Gecersiz', 'dahili', now(), now())");

        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriTelefonSurumu);
        // EF eslemi artik versiyon kolonu bekler; okumadan once son surume
        // tamamlanir (kolon mevcut satirlara 1 baslar).
        await uygulayici.UygulaAsync(dize, CustomersMigrationAdimlari.MusteriVersiyonSurumu);

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var kayitlar = await baglam.Musteriler.AsNoTracking()
            .Where(kayit => kayit.IsletmeId == isletme.Id)
            .ToDictionaryAsync(kayit => kayit.Ad, kayit => kayit.Telefon);
        Assert.Equal("05321234567", kayitlar["Eski"]); // en eski kayit numarayi tutar
        Assert.Null(kayitlar["Tekrar"]); // aktif tekrar kaldirildi
        Assert.Null(kayitlar["Gecersiz"]); // kanonik aralik disi artik silindi

        // Kisitlar artik aktif: ayni numarali yeni aktif kayit reddedilir.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, telefon, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', 'Yeni', '05321234567', now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_TelefonKanonicBicimdeKaliciOlur()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        var musteri = Musteri.Olustur(
            isletme.Id, MusteriTuru.Bireysel, "Ad", "+90 532 123 45 67", null, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Musteriler.Add(musteri);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.Musteriler.AsNoTracking().SingleAsync(kayit => kayit.Id == musteri.Id);
        Assert.Equal("905321234567", okunan.Telefon);
    }

    [Fact]
    public async Task Baglam_AyniIsletmedeAyniTelefonluIkinciAktifMusteri_UniqueKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        await MusteriKurAsync(dize, tenantBaglami, isletme, "0532 123 45 67");

        // ux_musteri_isletme_telefon: duplicate policy — ayni isletmede iki
        // aktif musteri ayni telefonu tasiyamaz (farkli bicimde yazilsa bile
        // kanonik rakam degeri cakisir).
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, telefon, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', 'Baska Ad', '05321234567', now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_PasifMusterininTelefonuSerbestKalir()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme, "0532 123 45 67");

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            var izlenen = await baglam.Musteriler.SingleAsync(kayit => kayit.Id == musteri.Id);
            izlenen.Pasiflestir(Simdi.AddHours(1));
            await baglam.SaveChangesAsync();
        }

        // Pasif kayit duplicate sayilmaz; numara yeni aktif musteriye verilebilir.
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Musteriler.Add(Musteri.Olustur(
                isletme.Id, MusteriTuru.Bireysel, "Baska Ad", "0532 123 45 67", null, Simdi));
            await baglam.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task Baglam_KanonicOlmayanTelefon_CheckKisitiReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        // ck_musteri_telefon_format: EF disi yazim da kanonik bicime zorlanir.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, telefon, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', 'Ad', '0532-123-45-67', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_GecersizMusteriAlanlari_CheckKisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);

        // ck_musteri_ad: whitespace-only ve >200; ck_musteri_pasif: pasif <
        // olusturma; ck_musteri_id_v7: v7 disi uuid — EF disi yazimlar zorlanir.
        foreach (var sql in new[]
        {
            "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', E' \t\n ', now(), now())",
            "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani, pasiflestirme_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', 'Ad', now(), now(), now() - interval '1 second')",
            "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{Guid.NewGuid()}', '{isletme.Id}', 'Bireysel', 'Ad', now(), now())",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }

        // 200+ karakter varchar(200) tip sinirina takilir (22001) — check'e
        // ulasmadan reddedilir; sinir her iki katmanda da korunur.
        var uzun = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.musteri (id, isletme_id, turu, ad, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Bireysel', repeat('a', 201), now(), now())"));
        Assert.Equal("22001", uzun.SqlState);
    }

    [Fact]
    public async Task Baglam_GecersizAdresAlanlari_CheckKisitlariReddeder()
    {
        var dize = await BosTenantVeritabaniAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var isletme = await IsletmeKurAsync(dize, tenantBaglami);
        var musteri = await MusteriKurAsync(dize, tenantBaglami, isletme);

        // ck_adres_baslik / ck_adres_satiri: whitespace-only; ck_adres_pasif:
        // pasif < olusturma.
        foreach (var sql in new[]
        {
            "INSERT INTO tup.musteri_adresi (id, isletme_id, musteri_id, baslik, adres_satiri, birincil_mi, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{musteri.Id}', E' \t ', 'Adres', false, now(), now())",
            "INSERT INTO tup.musteri_adresi (id, isletme_id, musteri_id, baslik, adres_satiri, birincil_mi, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{musteri.Id}', 'Merkez', E' \t\n\r ', false, now(), now())",
            "INSERT INTO tup.musteri_adresi (id, isletme_id, musteri_id, baslik, adres_satiri, birincil_mi, olusturma_zamani, guncelleme_zamani, pasiflestirme_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{musteri.Id}', 'Merkez', 'Adres', false, now(), now(), now() - interval '1 second')",
        })
        {
            var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(dize, sql));
            Assert.Equal("23514", hata.SqlState);
        }
    }

    private static async Task<Musteri> MusteriKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami,
        Isletme isletme, string? telefon = null)
    {
        var musteri = Musteri.Olustur(isletme.Id, MusteriTuru.Ticari, "Kara Market", telefon, null, Simdi);
        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        baglam.Musteriler.Add(musteri);
        await baglam.SaveChangesAsync();
        return musteri;
    }

    private async Task<string> BosTenantVeritabaniAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TumAdimlar)
            .UygulaAsync(dize, CustomersMigrationAdimlari.MusteriVersiyonSurumu);
        return dize;
    }

    private static async Task<Isletme> IsletmeKurAsync(
        string dize, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami)
    {
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using var baglam = new TenantOperationsTenantVeritabaniBaglami(
            new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
                .UseNpgsql(dize)
                .Options,
            tenantBaglami);
        baglam.Isletmeler.Add(isletme);
        await baglam.SaveChangesAsync();
        return isletme;
    }

    private static CustomersTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<CustomersTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        "1" == await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.tables " +
            $"WHERE table_schema = '{SqlTenantMigrationUygulayici.SemaAdi}' AND table_name = '{tablo}'");

    private static async Task<int> KayitSayisiAsync(string dize, string tablo) =>
        int.Parse(
            await TekDegerSorAsync(dize, $"SELECT count(*) FROM {tablo}"),
            System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<string> TekDegerSorAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        var deger = await komut.ExecuteScalarAsync();
        return deger?.ToString() ?? string.Empty;
    }

    private static async Task KomutCalistirAsync(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        await komut.ExecuteNonQueryAsync();
    }
}
