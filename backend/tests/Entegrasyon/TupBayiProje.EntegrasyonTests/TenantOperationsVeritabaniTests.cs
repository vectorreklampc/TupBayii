using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using TupBayiProje.Moduller.TenantOperations.Altyapi;
using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-86 / SOT-OPS-001 / ADR-016: Tenant Operations'in ilk tenant migration'i gercek
// tenant DB'sinde tup.isletme ve tup.sube tablolarini kurar; uygulama idempotent ve
// forward-only'dir, domain varliklari DbContext uzerinden kalici olur.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantOperationsVeritabaniTests(PostgreSqlKonteyneri postgreSql)
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task UygulaAsync_IlkSurum_IsletmeVeSubeTablolariniTupSemasindaKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);

        Assert.True(await TabloVarMiAsync(dize, "isletme"));
        Assert.True(await TabloVarMiAsync(dize, "sube"));
        Assert.True(await TabloVarMiAsync(dize, SqlTenantMigrationUygulayici.GecmisTablosu));
        Assert.Equal(
            TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu,
            await TekDegerSorAsync(dize, $"SELECT surum_id FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_TekrarCagri_IdempotentKalir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);

        Assert.Equal(
            "1", await TekDegerSorAsync(
                dize, $"SELECT count(*) FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task UygulaAsync_GeriSurum_Reddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        // Worker dusup daha yeni surumun uygulandigi bir DB'de eski hedef tekrar kosulamaz.
        await KomutCalistirAsync(
            dize, $"INSERT INTO tup.{SqlTenantMigrationUygulayici.GecmisTablosu} " +
                  "VALUES ('20261213000000_SonrakiAdim', now())");

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu));
        Assert.Contains("TENANT_MIG_SURUM_GERI", hata.Message);
    }

    [Fact]
    public async Task UygulaAsync_KatalogDisiHedef_Reddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        var hata = await Assert.ThrowsAsync<InvalidOperationException>(
            () => uygulayici.UygulaAsync(dize, "20260101000000_OlmayanSurum"));
        Assert.Contains("TENANT_MIG_HEDEF_BILINMIYOR", hata.Message);
    }

    [Fact]
    public void Kurucu_GecersizVeyaTekrarliSurum_Reddeder()
    {
        Assert.Throws<ArgumentException>(
            () => new SqlTenantMigrationUygulayici(
                [new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("gecersiz-surum", ["SELECT 1"])]));
        Assert.Throws<ArgumentException>(
            () => new SqlTenantMigrationUygulayici(
                [
                    new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("20261212000000_Adim", ["SELECT 1"]),
                    new TupBayiProje.Moduller.Tenancy.Sozlesmeler.TenantMigrationAdimi("20261212000000_Adim", ["SELECT 2"]),
                ]));
    }

    [Fact]
    public async Task Baglam_IsletmeVeSube_TupSemasindaKaliciOlur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Deneme Tup Bayii", Simdi);
        isletme.Guncelle("Deneme Tup Bayii", "1234567890", Simdi);
        // char_length sinirla uyum: domain karakter sayar, DB bayt degil — cok baytli
        // Turkce karakterler azami uzunlukta da check kisitindan gecmelidir.
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        sube.Pasiflestir(Simdi.AddMinutes(10));

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunanIsletme = await oku.Isletmeler.AsNoTracking().SingleAsync();
        Assert.Equal(isletme.Id, okunanIsletme.Id);
        Assert.Equal("Deneme Tup Bayii", okunanIsletme.Unvan);
        Assert.Equal("1234567890", okunanIsletme.VergiNumarasi);
        var okunanSube = await oku.Subeler.AsNoTracking().SingleAsync();
        Assert.Equal(sube.Id, okunanSube.Id);
        Assert.Equal("Merkez Sube", okunanSube.Ad);
        Assert.Equal(Simdi.AddMinutes(10), okunanSube.PasiflestirmeZamani);
    }

    [Fact]
    public async Task Baglam_CokBaytliAzamiUzunluk_CheckKisitindanGecer()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var isletme = Isletme.Olustur(new string('ç', Isletme.UnvanAzamiUzunlugu), Simdi);
        baglam.Isletmeler.Add(isletme);
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, new string('ş', Sube.AdAzamiUzunlugu), Simdi));

        await baglam.SaveChangesAsync();

        Assert.Equal(1, await baglam.Isletmeler.CountAsync());
        Assert.Equal(1, await baglam.Subeler.CountAsync());
    }

    [Fact]
    public async Task Baglam_IkinciIsletme_TekKayitKisitinaTakilir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        baglam.Isletmeler.Add(Isletme.Olustur("Birinci", Simdi));
        await baglam.SaveChangesAsync();
        baglam.Isletmeler.Add(Isletme.Olustur("Ikinci", Simdi));

        // Tenant basina tek isletme profili: ux_isletme_tek ikinci satiri reddeder.
        await Assert.ThrowsAsync<DbUpdateException>(() => baglam.SaveChangesAsync());
    }

    [Fact]
    public async Task Baglam_AyniAdliIkinciSube_TekilKisitinaTakilir()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.IsletmeVeSubeSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        await using var baglam = BaglamOlustur(dize, tenantBaglami);
        var isletme = Isletme.Olustur("Bayii", Simdi);
        baglam.Isletmeler.Add(isletme);
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, "Merkez", Simdi));
        await baglam.SaveChangesAsync();
        baglam.Subeler.Add(Sube.Olustur(isletme.Id, "Merkez", Simdi));

        await Assert.ThrowsAsync<DbUpdateException>(() => baglam.SaveChangesAsync());
    }

    [Fact]
    public async Task UygulaAsync_DepoSurumu_DepoTablosunuVeIkiGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoSurumu);

        Assert.True(await TabloVarMiAsync(dize, "depo"));
        Assert.Equal(
            "2", await TekDegerSorAsync(
                dize, $"SELECT count(*) FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_Depo_TuruVeReferanslariylaKaliciOlur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        var depo = Depo.Olustur(isletme.Id, sube.Id, "Sube Deposu", DepoTuru.SubeDepo, Simdi);
        var aracDepo = Depo.Olustur(isletme.Id, null, "Arac Deposu", DepoTuru.AracDepo, Simdi);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.Depolar.Add(depo);
            baglam.Depolar.Add(aracDepo);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.Depolar.AsNoTracking().SingleAsync(d => d.Id == depo.Id);
        Assert.Equal(DepoTuru.SubeDepo, okunan.Turu);
        Assert.Equal(sube.Id, okunan.SubeId);

        // turu kolonu kapali kume varchar olarak tutulur (durum kalibiyla ayni).
        Assert.Equal(
            "SubeDepo",
            await TekDegerSorAsync(dize, $"SELECT turu FROM tup.depo WHERE id = '{depo.Id}'"));
    }

    [Fact]
    public async Task Baglam_SubeDepoSubesiz_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // Domain kurali bypass edilse bile ck_depo_sube_turu ham SQL'i reddeder.
        var hata = await Assert.ThrowsAsync<Npgsql.PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.depo (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Depo', 'SubeDepo', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_OlmayanSubeyeReferans_FkKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // fk_depo_sube: olmayan subeye referans FK ihlalidir (ayni tenant DB icinde fiziksel butunluk).
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.depo (id, isletme_id, sube_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{Guid.CreateVersion7()}', " +
                "'Depo', 'SubeDepo', now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_GecersizDepoTuru_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.depo (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Depo', 'BilinmeyenTur', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task UygulaAsync_KullaniciAtamaSurumu_TablosuVeUcGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.KullaniciAtamaSurumu);

        Assert.True(await TabloVarMiAsync(dize, "kullanici_sube_atamasi"));
        Assert.Equal(
            "3", await TekDegerSorAsync(
                dize, $"SELECT count(*) FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_KullaniciSubeAtamasi_KimlikReferansiylaKaliciOlur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.KullaniciAtamaSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        // kullanici_id rastgele kimlik: tenant DB'de Identity'ye fiziksel FK yoktur.
        var atama = KullaniciSubeAtamasi.Olustur(
            isletme.Id, sube.Id, Guid.CreateVersion7(), Simdi);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.KullaniciSubeAtamalari.Add(atama);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.KullaniciSubeAtamalari.AsNoTracking().SingleAsync(a => a.Id == atama.Id);
        Assert.Equal(atama.KullaniciId, okunan.KullaniciId);
        Assert.Equal(sube.Id, okunan.SubeId);
        Assert.True(okunan.AktifMi);
    }

    [Fact]
    public async Task Baglam_CiftAktifAtama_UniqueKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.KullaniciAtamaSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        var kullaniciId = Guid.CreateVersion7();
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.KullaniciSubeAtamalari.Add(
                KullaniciSubeAtamasi.Olustur(isletme.Id, sube.Id, kullaniciId, Simdi));
            await baglam.SaveChangesAsync();
        }

        // ux_atama_kullanici_sube_aktif: ayni (kullanici, sube) ikinci aktif kayit alamaz.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.kullanici_sube_atamasi " +
                $"(id, isletme_id, sube_id, kullanici_id, olusturma_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{sube.Id}', '{kullaniciId}', now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_PasifAtamaSonrasiYenidenAtama_KabulEder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.KullaniciAtamaSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez Sube", Simdi);
        var kullaniciId = Guid.CreateVersion7();
        var ilk = KullaniciSubeAtamasi.Olustur(isletme.Id, sube.Id, kullaniciId, Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            baglam.KullaniciSubeAtamalari.Add(ilk);
            await baglam.SaveChangesAsync();
        }

        // Pasiflestirilen atama yerine ayni cift yeniden atanabilir.
        await KomutCalistirAsync(
            dize,
            $"UPDATE tup.kullanici_sube_atamasi " +
            $"SET pasiflestirme_zamani = olusturma_zamani + interval '1 second' WHERE id = '{ilk.Id}'");
        await KomutCalistirAsync(
            dize,
            $"INSERT INTO tup.kullanici_sube_atamasi " +
            $"(id, isletme_id, sube_id, kullanici_id, olusturma_zamani) " +
            $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{sube.Id}', '{kullaniciId}', now())");

        Assert.Equal(
            "2", await TekDegerSorAsync(
                dize,
                $"SELECT count(*) FROM tup.kullanici_sube_atamasi WHERE kullanici_id = '{kullaniciId}'"));
    }

    [Fact]
    public async Task Baglam_OlmayanSubeyeAtama_FkKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.KullaniciAtamaSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.kullanici_sube_atamasi " +
                $"(id, isletme_id, sube_id, kullanici_id, olusturma_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{Guid.CreateVersion7()}', " +
                $"'{Guid.CreateVersion7()}', now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task UygulaAsync_UrunSurumu_TablosuVeDortGecmisKaydiniKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunSurumu);

        Assert.True(await TabloVarMiAsync(dize, "urun"));
        Assert.Equal(
            "4", await TekDegerSorAsync(
                dize, $"SELECT count(*) FROM tup.{SqlTenantMigrationUygulayici.GecmisTablosu}"));
    }

    [Fact]
    public async Task Baglam_Urun_TuruVeAdiylaKaliciOlur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunKatalogSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var urun = Urun.Olustur(isletme.Id, "12kg Mutfak Tupu", UrunTuru.Tup, Simdi);

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Urunler.Add(urun);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.Urunler.AsNoTracking().SingleAsync(u => u.Id == urun.Id);
        Assert.Equal(UrunTuru.Tup, okunan.Turu);
        Assert.Equal("Tup", await TekDegerSorAsync(dize, $"SELECT turu FROM tup.urun WHERE id = '{urun.Id}'"));
    }

    [Fact]
    public async Task Baglam_AyniAdliIkinciUrun_UniqueKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunKatalogSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Urunler.Add(Urun.Olustur(isletme.Id, "12kg Mutfak Tupu", UrunTuru.Tup, Simdi));
            await baglam.SaveChangesAsync();
        }

        // ux_urun_isletme_ad: ayni isletmede urun adi tekil.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.urun (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '12kg Mutfak Tupu', 'Diger', now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_GecersizUrunTuru_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.urun (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Urun', 'BilinmeyenTur', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Baglam_SadeceBoslukDisiBeyazKarakterliAd_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // Domain string.Trim sekme/satir sonu kirpar; DB kisiti ayni kapsami
        // btrim charlist ile zorlar — sekmeden olusan ad tutunamaz.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                $"INSERT INTO tup.urun (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', E'\\t\\t', 'Tup', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task SonSurum_IsletmeOperasyonAyarlariTablosunuKurar()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.OperasyonAyarSurumu);

        Assert.True(await TabloVarMiAsync(dize, "isletme_operasyon_ayarlari"));
    }

    [Fact]
    public async Task Baglam_IsletmeOperasyonAyarlari_EfIleKaydedipOkur()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.OperasyonAyarSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var ayarlar = IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi);
        ayarlar.Guncelle(true, false, false, false, true, false, Simdi.AddMinutes(10));

        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.IsletmeOperasyonAyarlari.Add(ayarlar);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.IsletmeOperasyonAyarlari.AsNoTracking()
            .SingleAsync(a => a.IsletmeId == isletme.Id);
        Assert.True(okunan.NegatifStokIzinli);
        Assert.False(okunan.FiyatDegisikligiYoneticiOnayiZorunlu);
        Assert.False(okunan.KrediLimitAsimiYoneticiOnayiZorunlu);
        Assert.False(okunan.SayimFarkiGerekceZorunlu);
        Assert.True(okunan.FarkliMarkaDegisimiIzinli);
        Assert.False(okunan.GunSonuFarkOnayiZorunlu);
    }

    [Fact]
    public async Task Baglam_AyniIsletmeIcinIkinciAyarKaydi_UniqueKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.OperasyonAyarSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.IsletmeOperasyonAyarlari.Add(IsletmeOperasyonAyarlari.Olustur(isletme.Id, Simdi));
            await baglam.SaveChangesAsync();
        }

        // ux_ayar_isletme: isletme basina tek ayar kaydi.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.isletme_operasyon_ayarlari " +
                "(id, isletme_id, negatif_stok_izinli, fiyat_degisikligi_yonetici_onayi_zorunlu, " +
                "kredi_limit_asimi_yonetici_onayi_zorunlu, sayim_farki_gerekce_zorunlu, " +
                "farkli_marka_degisimi_izinli, gun_sonu_fark_onayi_zorunlu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', false, true, true, true, false, true, now(), now())"));
        Assert.Equal("23505", hata.SqlState);
    }

    [Fact]
    public async Task Uretici_SiraliVeBicimliNumaraUretir()
    {
        var (dize, tenantBaglami) = await BelgeSemaKurAsync();
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        await using var yazici = BaglamOlustur(dize, tenantBaglami);
        var uretici = new BelgeNumaraUretici(yazici);

        Assert.Equal("ORD-2026-000001", await uretici.SonrakiNumaraAsync(isletme.Id, BelgeTuru.Siparis, 2026));
        Assert.Equal("ORD-2026-000002", await uretici.SonrakiNumaraAsync(isletme.Id, BelgeTuru.Siparis, 2026));
        // Tur ve yil basina ayri sayac: farkli tur ve yil kendi serisini baslatir.
        Assert.Equal("SAT-2026-000001", await uretici.SonrakiNumaraAsync(isletme.Id, BelgeTuru.Satis, 2026));
        Assert.Equal("ORD-2027-000001", await uretici.SonrakiNumaraAsync(isletme.Id, BelgeTuru.Siparis, 2027));
    }

    [Fact]
    public async Task Uretici_EszamanliCagrilarda_TekrarVeAtlamaUretmez()
    {
        var (dize, tenantBaglami) = await BelgeSemaKurAsync();
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // Atomik ON CONFLICT DO UPDATE: 8 paralel istek 1..8 araligini
        // tekrarsiz ve atlama olmadan bolusur.
        var numaralar = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var es = BaglamOlustur(dize, tenantBaglami);
            return await new BelgeNumaraUretici(es).SonrakiNumaraAsync(isletme.Id, BelgeTuru.Siparis, 2026);
        }));

        var siralar = numaralar
            .Select(n => int.Parse(n["ORD-2026-".Length..], System.Globalization.CultureInfo.InvariantCulture))
            .OrderBy(s => s)
            .ToArray();
        Assert.Equal(Enumerable.Range(1, 8), siralar);
    }

    [Fact]
    public async Task SayacTablosu_BilinmeyenTuru_DbKisitiReddeder()
    {
        var (dize, tenantBaglami) = await BelgeSemaKurAsync();
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.belge_numara_sayaci (id, isletme_id, turu, yil, son_sira, olusturma_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'XYZ', 2026, 1, now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    private async Task<(string, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami)>
        BelgeSemaKurAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        return (dize, SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur()));
    }


    // TBP-92: sinir negatif testleri — her kisitin reddedilen yuzu.

    [Fact]
    public async Task Depo_SubeDepoOlmayanTurSubeli_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // ck_depo_sube_turu'nun ikinci yari: AnaDepo sube_id tasiyamaz.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.depo (id, isletme_id, ad, turu, sube_id, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Depo', 'AnaDepo', '{Guid.CreateVersion7()}', now(), now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Depo_OlusturmaOncesiPasifZamani_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // ck_depo_pasif: pasiflestirme olusturmadan once olamaz.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.depo (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani, pasiflestirme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'Depo', 'AnaDepo', now(), now(), now() - interval '1 hour')"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Atama_OlusturmaOncesiPasifZamani_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        var sube = Sube.Olustur(isletme.Id, "Merkez", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            baglam.Subeler.Add(sube);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.kullanici_sube_atamasi (id, isletme_id, sube_id, kullanici_id, olusturma_zamani, pasiflestirme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', '{sube.Id}', '{Guid.CreateVersion7()}', now(), now() - interval '1 hour')"));
        Assert.Equal("23514", hata.SqlState);
    }

    [Fact]
    public async Task Urun_OlmayanIsletmeyeReferans_FkKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // fk_urun_isletme: var olmayan isletmeye urun baglanamaz.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.urun (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', 'Urun', 'Tup', now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Sube_OlmayanIsletmeyeReferans_FkKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.sube (id, isletme_id, ad, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', 'Sube', now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Ayar_OlmayanIsletmeyeReferans_FkKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.isletme_operasyon_ayarlari " +
                "(id, isletme_id, negatif_stok_izinli, fiyat_degisikligi_yonetici_onayi_zorunlu, " +
                "kredi_limit_asimi_yonetici_onayi_zorunlu, sayim_farki_gerekce_zorunlu, " +
                "farkli_marka_degisimi_izinli, gun_sonu_fark_onayi_zorunlu, olusturma_zamani, guncelleme_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{Guid.CreateVersion7()}', false, true, true, true, false, true, now(), now())"));
        Assert.Equal("23503", hata.SqlState);
    }

    [Fact]
    public async Task Sayac_SifirSira_DbKisitiReddeder()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);
        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.BelgeNumaraSurumu);
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());

        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Isletmeler.Add(isletme);
            await baglam.SaveChangesAsync();
        }

        // ck_belge_sayac_sira: sayac yalniz pozitif tutulabilir.
        var hata = await Assert.ThrowsAsync<PostgresException>(
            () => KomutCalistirAsync(
                dize,
                "INSERT INTO tup.belge_numara_sayaci (id, isletme_id, turu, yil, son_sira, olusturma_zamani) " +
                $"VALUES ('{Guid.CreateVersion7()}', '{isletme.Id}', 'ORD', 2026, 0, now())"));
        Assert.Equal("23514", hata.SqlState);
    }

    private static TenantOperationsTenantVeritabaniBaglami BaglamOlustur(
        string baglantiDizesi, TupBayiProje.Moduller.Tenancy.Sozlesmeler.DogrulanmisTenantBaglami tenantBaglami) =>
        new(new DbContextOptionsBuilder<TenantOperationsTenantVeritabaniBaglami>()
            .UseNpgsql(baglantiDizesi)
            .Options,
            tenantBaglami);

    // TBP-270 AC-1: eski surumde yazilmis urun yukseltmeden sonra Adet
    // birimiyle ve bos katalog alanlariyla okunur.
    [Fact]
    public async Task UygulaAsync_UrunKatalogSurumu_MevcutUrunuAdetleKorur()
    {
        var (dize, isletmeId) = await KatalogOncesiIsletmeKurAsync();
        var urunId = Guid.CreateVersion7();
        await KomutCalistirAsync(
            dize,
            "INSERT INTO tup.urun (id, isletme_id, ad, turu, olusturma_zamani, guncelleme_zamani) " +
            $"VALUES ('{urunId}', '{isletmeId}', 'Ev Tupu', 'Tup', now(), now())");
        var uygulayici = new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar);

        await uygulayici.UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunKatalogSurumu);

        await using var oku = BaglamOlustur(dize, SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur()));
        var urun = await oku.Urunler.AsNoTracking().SingleAsync(u => u.Id == urunId);
        Assert.Equal(UrunBirimi.Adet, urun.Birim);
        Assert.Null(urun.Barkod);
        Assert.Null(urun.TupTuruId);
    }

    // AC-2: domain kurallari dogrudan SQL yaziminda da tutunur.
    [Theory]
    [InlineData("Diger", "'Ton'", "NULL", "NULL", "NULL", "23514")]
    [InlineData("Diger", "'Adet'", "'869 001'", "NULL", "NULL", "23514")]
    [InlineData("Diger", "'Adet'", "NULL", "'../soba'", "NULL", "23514")]
    [InlineData("Tup", "'Kilogram'", "NULL", "NULL", "NULL", "23514")]
    [InlineData("Diger", "'Adet'", "NULL", "NULL", "gen_random_uuid()", "23514")]
    public async Task UrunKatalog_GecersizAlan_DbKisitiReddeder(
        string turu, string birim, string barkod, string gorsel, string tupTuruId, string durum)
    {
        var (dize, isletmeId) = await KatalogluIsletmeKurAsync();

        var hata = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Urun", turu, birim, barkod, gorsel, tupTuruId)));

        Assert.Equal(durum, hata.SqlState);
    }

    [Fact]
    public async Task UrunKatalog_AyniBarkod_UniqueKisitiReddeder()
    {
        var (dize, isletmeId) = await KatalogluIsletmeKurAsync();
        var tupTuru = $"'{Guid.CreateVersion7()}'";
        await KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Ev Tupu", "Tup", "'Adet'", "'869001'", "NULL", tupTuru));
        // Bos barkod ve bos bag birden cok urunde olabilir.
        await KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Soba", "Diger", "'Adet'", "NULL", "NULL", "NULL"));
        await KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Boru", "Diger", "'Metre'", "NULL", "NULL", "NULL"));

        var barkod = await Assert.ThrowsAsync<PostgresException>(() => KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Kopya", "Diger", "'Adet'", "'869001'", "NULL", "NULL")));
        // Ayni tup turu birden cok satis urununde olabilir (or. kampanya urunu).
        await KomutCalistirAsync(
            dize, KatalogluUrunEkleSql(isletmeId, "Kampanya Tup", "Tup", "'Adet'", "NULL", "NULL", tupTuru));

        Assert.Equal(("23505", "ux_urun_isletme_barkod"), (barkod.SqlState, barkod.ConstraintName));
    }

    [Fact]
    public async Task Baglam_UrunKatalogBilgisi_KaliciOlur()
    {
        var (dize, isletmeId) = await KatalogluIsletmeKurAsync();
        var tenantBaglami = SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur());
        var urun = Urun.Olustur(isletmeId, "Komur", UrunTuru.Diger, Simdi);
        urun.KatalogBilgisiYaz(
            new UrunKatalogBilgisi(UrunBirimi.Kilogram, "8690000000012", "Yakıt", "komur"), Simdi);
        await using (var baglam = BaglamOlustur(dize, tenantBaglami))
        {
            baglam.Urunler.Add(urun);
            await baglam.SaveChangesAsync();
        }

        await using var oku = BaglamOlustur(dize, tenantBaglami);
        var okunan = await oku.Urunler.AsNoTracking().SingleAsync(u => u.Id == urun.Id);
        Assert.Equal(
            (UrunBirimi.Kilogram, "8690000000012", "Yakıt", "komur"),
            (okunan.Birim, okunan.Barkod, okunan.Ozellik, okunan.GorselAnahtari));
    }

    private async Task<(string Dize, Guid IsletmeId)> KatalogluIsletmeKurAsync()
    {
        var (dize, isletmeId) = await KatalogOncesiIsletmeKurAsync();
        await new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar)
            .UygulaAsync(dize, TenantOperationsMigrationAdimlari.UrunKatalogSurumu);
        return (dize, isletmeId);
    }

    private async Task<(string Dize, Guid IsletmeId)> KatalogOncesiIsletmeKurAsync()
    {
        var dize = await postgreSql.BosVeritabaniOlusturAsync();
        await new SqlTenantMigrationUygulayici(TenantOperationsMigrationAdimlari.Adimlar)
            .UygulaAsync(dize, TenantOperationsMigrationAdimlari.DepoBilesikAnahtarSurumu);
        var isletme = Isletme.Olustur("Bayii", Simdi);
        await using var baglam = BaglamOlustur(dize, SentetikTenantBaglamiCozucu.Coz(Tenant.Olustur()));
        baglam.Isletmeler.Add(isletme);
        await baglam.SaveChangesAsync();
        return (dize, isletme.Id);
    }

    private static string KatalogluUrunEkleSql(
        Guid isletmeId, string ad, string turu, string birim, string barkod, string gorsel, string tupTuruId) =>
        "INSERT INTO tup.urun (id, isletme_id, ad, turu, birim, barkod, gorsel_anahtari, tup_turu_id, " +
        "olusturma_zamani, guncelleme_zamani) " +
        $"VALUES ('{Guid.CreateVersion7()}', '{isletmeId}', '{ad}', '{turu}', {birim}, {barkod}, {gorsel}, " +
        $"{tupTuruId}, now(), now())";

    private static async Task<bool> TabloVarMiAsync(string dize, string tablo) =>
        "1" == await TekDegerSorAsync(
            dize,
            "SELECT 1 FROM information_schema.tables " +
            $"WHERE table_schema = '{SqlTenantMigrationUygulayici.SemaAdi}' AND table_name = '{tablo}'");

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
