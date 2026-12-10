using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Audit.Altyapi;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-60 uctan uca: gercek PostgreSQL Master/Audit (tenancy_runtime metadata okur, audit_runtime karar yazar) ile
// gercek non-dev TLS OpenBao ayni kapida birlesir. Tenant DB baglantisi acilmaz; metadata sunucusu .invalid'dir.
// Assert mesajlari yalniz kategori/sinif yazar; parola, ref, host, kullanici, token veya connection string yazilmaz.
[Collection(PostgreSqlKoleksiyonu.Ad)]
public sealed class TenantSecretGercekUctanUcaTests(PostgreSqlKonteyneri postgreSql, OpenBaoKonteyneri openBao)
    : IClassFixture<OpenBaoKonteyneri>
{
    private const string Sunucu = "pg-tenant-01.test.invalid";
    private const int Port = 5432;
    private static readonly TimeSpan DisButce = TimeSpan.FromSeconds(12);
    private static readonly TenantVeritabaniSunucuIzinListesi IzinListesi = new([$"{Sunucu}:{Port}"]);

    [Fact]
    public async Task UrunFacade_DiVeGercekStorelarla_AuditSonrasiTekSalimYapar()
    {
        var adminDizesi = await MasterHazirlaAsync();
        var tenancyDizesi = postgreSql.TenancyRuntimeBaglantiDizesi(adminDizesi);
        var audit = new DenetimYazici(postgreSql.AuditRuntimeBaglantiDizesi(adminDizesi));
        var baglam = await DogrulanmisBaglamYukleAsync(tenancyDizesi, openBao.TenantA);
        var klasor = Path.Combine(Path.GetTempPath(), $"tbp60-facade-{Guid.NewGuid():N}");
        Directory.CreateDirectory(klasor);
        var roleIdYolu = Path.Combine(klasor, "role-id");
        var wrappedYolu = Path.Combine(klasor, "wrapped-id");

        try
        {
            await File.WriteAllTextAsync(roleIdYolu, openBao.RoleId);
            if (OperatingSystem.IsLinux())
                File.SetUnixFileMode(roleIdYolu, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            OpenBaoAppRoleKimlikDosyasi.AtomikWrappedSecretIdYayinla(wrappedYolu, openBao.WrappedSecretIdAl());
            using var secret = new OpenBaoTenantVeritabaniSecretSaglayicisi(
                OpenBaoKonteyneri.KokAdres,
                openBao.Ca,
                roleIdYolu,
                wrappedYolu,
                (_, iptal) => new ValueTask<Stream>(openBao.TcpAcAsync(iptal)));
            using var hizmetler = new ServiceCollection()
                .AddSingleton(new TenantVeritabaniMetadataSaglayicisi(tenancyDizesi, [$"{Sunucu}:{Port}"]))
                .AddSingleton(audit)
                .AddSingleton<ITenantVeritabaniSecretSaglayicisi>(secret)
                .AddScoped<TenantSecretOkumaYolu>()
                .BuildServiceProvider();
            using var kapsam = hizmetler.CreateScope();
            using var butce = new CancellationTokenSource(DisButce);

            var sonuc = await kapsam.ServiceProvider.GetRequiredService<TenantSecretOkumaYolu>()
                .OkuAsync(baglam, butce.Token);

            Assert.Equal(TenantSecretAuditSonucSinifi.Salindi, sonuc.Sinif);
            Assert.True(
                string.Equals(openBao.GuncelParola(openBao.TenantA), sonuc.Parola?.Deger, StringComparison.Ordinal),
                "Salinan parola izinli tenant'in sentetik parolasi degil.");
            Assert.False(File.Exists(wrappedYolu), "Wrapped SecretID urun provider'i tarafindan tek kullanimda tuketilmedi.");
            Assert.Equal(1, await SkalerAsync<long>(adminDizesi, "SELECT count(*) FROM master.denetim_kaydi"));
            Assert.Equal("IZIN_VERILDI", await SkalerAsync<string>(adminDizesi, "SELECT sonuc FROM master.denetim_kaydi"));
            Assert.Equal(openBao.TenantA, await SkalerAsync<Guid>(adminDizesi, "SELECT tenant_id FROM master.denetim_kaydi"));
            await SizintiTaramasiAsync(adminDizesi);
        }
        finally
        {
            Directory.Delete(klasor, recursive: true);
        }
    }

    [Fact]
    public async Task IzinliTenant_ParolaYalnizKaliciAuditSonrasiSalinirVeTekIzinSatiriYazilir()
    {
        var kosu = await KosAsync(openBao.TenantA);

        Assert.Equal(TenantSecretAuditSonucSinifi.Salindi, kosu.Sonuc.Sinif);
        Assert.True(
            string.Equals(kosu.Sonuc.Parola?.Deger, openBao.GuncelParola(openBao.TenantA), StringComparison.Ordinal),
            "Salinan parola izinli tenant'in guncel parolasi degil.");
        Assert.Equal(["metadata", "secret-okundu", "audit-Kalici"], kosu.Olaylar);
        Assert.Same(kosu.Baglam, kosu.Karar?.TenantBaglami);
        await TekAuditSatiriniDogrulaAsync(kosu, "IZIN_VERILDI", null);
        Assert.False(
            await SkalerAsync<bool>(kosu.AdminDizesi, """
                SELECT has_table_privilege('tenancy_runtime', 'master.tenant_veritabani', 'INSERT, UPDATE, DELETE, TRUNCATE')
                    OR has_column_privilege('tenancy_runtime', 'master.tenant_veritabani', 'id', 'SELECT')
                    OR has_any_column_privilege('tenancy_runtime', 'master.tenant_veritabani', 'INSERT, UPDATE')
                    OR has_any_column_privilege('tenancy_runtime', 'master.denetim_kaydi', 'SELECT, INSERT, UPDATE')
                    OR has_table_privilege('tenancy_runtime', 'master.tenant', 'INSERT, UPDATE, DELETE, TRUNCATE')
                """),
            "tenancy_runtime metadata okuma disinda yetki almamali.");
        await SizintiTaramasiAsync(kosu.AdminDizesi);
    }

    [Fact]
    public async Task AyniKararIkiKezYazilirsa_CanonicalTekrarIleParolaSalinirVeSatirTekKalir()
    {
        var kosu = await KosAsync(openBao.TenantB, kararIkiKezYazilsin: true);

        Assert.Equal([DenetimYazmaSonucu.Kalici, DenetimYazmaSonucu.Tekrar], kosu.AuditSonuclari);
        Assert.Equal(TenantSecretAuditSonucSinifi.Salindi, kosu.Sonuc.Sinif);
        Assert.True(
            string.Equals(kosu.Sonuc.Parola?.Deger, openBao.GuncelParola(openBao.TenantB), StringComparison.Ordinal),
            "Tekrar kararindan sonra salinan parola izinli tenant'in parolasi degil.");
        Assert.Equal(["metadata", "secret-okundu", "audit-Tekrar"], kosu.Olaylar);
        await TekAuditSatiriniDogrulaAsync(kosu, "IZIN_VERILDI", null);
        await SizintiTaramasiAsync(kosu.AdminDizesi);
    }

    [Fact]
    public async Task PolitikaDisiTenant_GercekOpenBao403IleReddedilirVeRetSatiriYazilir()
    {
        var kosu = await KosAsync(openBao.TenantC);

        Assert.Equal(TenantSecretAuditSonucSinifi.Reddedildi, kosu.Sonuc.Sinif);
        Assert.Null(kosu.Sonuc.Parola);
        Assert.Equal(["metadata", $"secret-{OpenBaoOkumaHataSinifi.YetkiReddedildi}", "audit-Kalici"], kosu.Olaylar);
        await TekAuditSatiriniDogrulaAsync(kosu, "REDDEDILDI", "ERISIM_REDDEDILDI");
        await SizintiTaramasiAsync(kosu.AdminDizesi);
    }

    [Fact]
    public async Task OpenBaoOkumasindanSonraAuditYazilamazsa_BelirsizDonerParolaSalinmazSatirYok()
    {
        var kosu = await KosAsync(openBao.TenantA, auditParolasiYanlis: true);

        Assert.Equal(TenantSecretAuditSonucSinifi.Belirsiz, kosu.Sonuc.Sinif);
        Assert.Null(kosu.Sonuc.Parola);
        Assert.Equal(["metadata", "secret-okundu", "audit-BelirsizGuvenliHata"], kosu.Olaylar);
        Assert.Equal(0, await SkalerAsync<long>(kosu.AdminDizesi, "SELECT count(*) FROM master.denetim_kaydi"));
        await SizintiTaramasiAsync(kosu.AdminDizesi);
    }

    private async Task<Kosu> KosAsync(Guid tenantId, bool auditParolasiYanlis = false, bool kararIkiKezYazilsin = false)
    {
        var adminDizesi = await MasterHazirlaAsync();
        var tenancyDizesi = postgreSql.TenancyRuntimeBaglantiDizesi(adminDizesi);
        var yazici = new DenetimYazici(postgreSql.AuditRuntimeBaglantiDizesi(adminDizesi, yanlisParola: auditParolasiYanlis));
        var baglam = await DogrulanmisBaglamYukleAsync(tenancyDizesi, tenantId);

        using var giris = openBao.GirisOlustur();
        var secretId = await giris.WrappedSecretIdCozAsync(openBao.WrappedSecretIdAl());
        openBao.HassasDegerEkle("secret-id", secretId);
        using var tokenSaglayici = new OpenBaoAppRoleTokenSaglayici(giris, openBao.RoleId, secretId);
        using var okuyucu = openBao.OkuyucuOlustur();

        var olaylar = new List<string>();
        var auditSonuclari = new List<DenetimYazmaSonucu>();
        DenetimKarari? karar = null;
        var kapi = new TenantSecretAuditKapisi(
            async iptal =>
            {
                await using var master = PostgreSqlKonteyneri.BaglamOlustur(tenancyDizesi);
                var metadata = await new TenantVeritabaniMetadataOkuyucu(master, IzinListesi).OkuAsync(baglam, iptal);
                olaylar.Add("metadata");
                return metadata;
            },
            async (metadata, iptal) =>
            {
                try
                {
                    var parola = await okuyucu.OkuAsync(metadata, tokenSaglayici, iptal);
                    olaylar.Add("secret-okundu");
                    return parola;
                }
                catch (OpenBaoOkumaHatasi hata)
                {
                    olaylar.Add($"secret-{hata.Sinif}");
                    throw;
                }
            },
            async (gelen, iptal) =>
            {
                karar = gelen;
                var sonuc = await yazici.YazAsync(gelen, iptal);
                auditSonuclari.Add(sonuc);
                if (kararIkiKezYazilsin)
                {
                    sonuc = await yazici.YazAsync(gelen, iptal);
                    auditSonuclari.Add(sonuc);
                }

                olaylar.Add($"audit-{sonuc}");
                return sonuc;
            });

        TenantSecretAuditSonucu kapiSonucu;
        using (var butce = new CancellationTokenSource(DisButce))
        {
            kapiSonucu = await kapi.OkuVeYetkilendirAsync(baglam, butce.Token);
        }

        // Token kapi icinde alindi; ayni saglayici onbellekteki degeri dondurur, yeni giris yapmaz.
        openBao.HassasDegerEkle("approle-token", (await tokenSaglayici.AlAsync()).Deger);
        return new Kosu(adminDizesi, baglam, kapiSonucu, olaylar, auditSonuclari, karar);
    }

    // Bos DB: Tenancy + Audit migration, fixture tenant kimlikleri raw sentetik satir olarak, tam metadata ve runtime grant'leri.
    private async Task<string> MasterHazirlaAsync()
    {
        var adminDizesi = await postgreSql.BosVeritabaniOlusturAsync();
        await using (var tenancy = PostgreSqlKonteyneri.BaglamOlustur(adminDizesi))
        {
            await tenancy.Database.MigrateAsync();
        }

        await using (var audit = PostgreSqlKonteyneri.DenetimBaglamiOlustur(adminDizesi))
        {
            await audit.Database.MigrateAsync();
        }

        await using (var baglanti = new NpgsqlConnection(adminDizesi))
        {
            await baglanti.OpenAsync();
            foreach (var (tenantId, harf) in TenantMetadatalari())
            {
                await using var batch = new NpgsqlBatch(baglanti);
                var tenant = new NpgsqlBatchCommand("INSERT INTO master.tenant (id) VALUES ($1)");
                tenant.Parameters.AddWithValue(tenantId);
                var metadata = new NpgsqlBatchCommand(
                    """
                    INSERT INTO master.tenant_veritabani
                        (id, tenant_id, sunucu, port, veritabani_adi, kullanici_adi, secret_referansi)
                    VALUES ($1, $2, $3, $4, $5, $6, $7)
                    """);
                metadata.Parameters.AddWithValue(Guid.CreateVersion7());
                metadata.Parameters.AddWithValue(tenantId);
                metadata.Parameters.AddWithValue(Sunucu);
                metadata.Parameters.AddWithValue(Port);
                metadata.Parameters.AddWithValue(VeritabaniAdi(harf));
                metadata.Parameters.AddWithValue(KullaniciAdi(harf));
                metadata.Parameters.AddWithValue(SecretReferansi(tenantId));
                batch.BatchCommands.Add(tenant);
                batch.BatchCommands.Add(metadata);
                await batch.ExecuteNonQueryAsync();
            }
        }

        await PostgreSqlKonteyneri.AuditYetkileriniUygulaAsync(adminDizesi);
        await PostgreSqlKonteyneri.TenancyOkumaYetkisiniUygulaAsync(adminDizesi);
        return adminDizesi;
    }

    // Server-side baglam: Tenant tenancy_runtime ile Master'dan yuklenir, yalniz Tenancy cozucusu baglam uretir.
    private static async Task<DogrulanmisTenantBaglami> DogrulanmisBaglamYukleAsync(string tenancyDizesi, Guid tenantId)
    {
        await using var master = PostgreSqlKonteyneri.BaglamOlustur(tenancyDizesi);
        var tenant = await master.Set<Tenant>().AsNoTracking().SingleAsync(t => t.Id == tenantId);
        return SentetikTenantBaglamiCozucu.Coz(tenant);
    }

    private static async Task TekAuditSatiriniDogrulaAsync(Kosu kosu, string sonuc, string? gerekce)
    {
        await using var baglanti = new NpgsqlConnection(kosu.AdminDizesi);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(
            "SELECT karar_id, servis_kimligi, tenant_id, correlation_id, islem, sonuc, gerekce_kodu FROM master.denetim_kaydi",
            baglanti);
        await using var okuyucu = await komut.ExecuteReaderAsync();
        Assert.True(await okuyucu.ReadAsync(), "Audit satiri yok.");
        Assert.True(okuyucu.GetGuid(0) == kosu.Karar?.KararKimligi.TestDegeri, "Audit satiri kapinin kararina ait degil.");
        Assert.Equal("audit_runtime", okuyucu.GetString(1));
        Assert.True(okuyucu.GetGuid(2) == kosu.Baglam.TenantId, "Audit satiri dogrulanmis tenant'a ait degil.");
        Assert.True(okuyucu.GetGuid(3) == kosu.Karar?.CorrelationKimligi.TestDegeri, "Audit correlation kimligi eslesmedi.");
        Assert.Equal("TENANT_SECRET_OKUMA_KARARI", okuyucu.GetString(4));
        Assert.Equal(sonuc, okuyucu.GetString(5));
        Assert.Equal(gerekce, okuyucu.IsDBNull(6) ? null : okuyucu.GetString(6));
        Assert.False(await okuyucu.ReadAsync(), "Birden fazla audit satiri var.");
    }

    // Ham OpenBao audit dosyasi ve Master audit store'u o ana kadarki tum hassas degerlere karsi taranir.
    // Ham metin veya deger yazilmaz; mesaj yalniz kategori tasir.
    private async Task SizintiTaramasiAsync(string adminDizesi)
    {
        var openBaoAudit = await openBao.AuditKaydiniOkuAsync();
        foreach (var (kategori, deger) in openBao.HassasDegerler())
            Assert.False(openBaoAudit.Contains(deger, StringComparison.Ordinal), $"OpenBao audit kaydinda duz metin hassas deger var: {kategori}");

        var masterAudit = await SkalerAsync<string>(adminDizesi,
            "SELECT coalesce(string_agg(row_to_json(d)::text, E'\\n'), '') FROM master.denetim_kaydi d");
        foreach (var (kategori, deger) in MasterHassasDegerleri(adminDizesi))
            Assert.False(masterAudit.Contains(deger, StringComparison.Ordinal), $"Master audit satirinda hassas deger var: {kategori}");
    }

    private IEnumerable<(string Kategori, string Deger)> MasterHassasDegerleri(string adminDizesi)
    {
        foreach (var (kategori, deger) in openBao.HassasDegerler())
            yield return (kategori, deger);
        foreach (var (tenantId, harf) in TenantMetadatalari())
        {
            yield return ("tenant-parolasi", openBao.GuncelParola(tenantId));
            yield return ("secret-referansi", SecretReferansi(tenantId));
            yield return ("tenant-veritabani-adi", VeritabaniAdi(harf));
            yield return ("tenant-kullanici-adi", KullaniciAdi(harf));
        }

        yield return ("tenant-sunucusu", Sunucu);
        foreach (var (kategori, dize) in new[]
        {
            ("admin-baglanti", adminDizesi),
            ("tenancy-runtime-baglanti", postgreSql.TenancyRuntimeBaglantiDizesi(adminDizesi)),
            ("audit-runtime-baglanti", postgreSql.AuditRuntimeBaglantiDizesi(adminDizesi)),
        })
        {
            var olusturucu = new NpgsqlConnectionStringBuilder(dize);
            yield return (kategori, dize);
            yield return ($"{kategori}-parola", olusturucu.Password!);
            yield return ($"{kategori}-host", olusturucu.Host!);
        }

        yield return ("tenancy-runtime-kullanici", "tenancy_runtime");
    }

    private IEnumerable<(Guid TenantId, char Harf)> TenantMetadatalari() =>
        [(openBao.TenantA, 'a'), (openBao.TenantB, 'b'), (openBao.TenantC, 'c')];

    private static string VeritabaniAdi(char harf) => $"tbp_tenant_{harf}_db";

    private static string KullaniciAdi(char harf) => $"tbp_tenant_{harf}_kullanici";

    private static string SecretReferansi(Guid tenantId) => $"tenants/{tenantId:D}/db";

    private static async Task<T> SkalerAsync<T>(string dize, string sql)
    {
        await using var baglanti = new NpgsqlConnection(dize);
        await baglanti.OpenAsync();
        await using var komut = new NpgsqlCommand(sql, baglanti);
        return (T)(await komut.ExecuteScalarAsync())!;
    }

    private sealed record Kosu(
        string AdminDizesi,
        DogrulanmisTenantBaglami Baglam,
        TenantSecretAuditSonucu Sonuc,
        IReadOnlyList<string> Olaylar,
        IReadOnlyList<DenetimYazmaSonucu> AuditSonuclari,
        DenetimKarari? Karar);
}
