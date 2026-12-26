using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Domain;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-65 / SOT-PRV-001 / ADR-016: provisioning isinin fiziksel karsiligi. Kuyruktaki is
// claim'lenir (tekil tenant_id kisiti + xmin concurrency), metadata satirindaki sunucuda
// veritabani ve kanonik tenant semasi idempotent kurulur, sonuc is state makinesine yazilir.
// Yonetim baglantisi ADR-015 geregi PgBouncer'i atlayan dogrudan hattir; metadata.sunucu
// ise uygulamanin gittigi uctur — ikisi ayni fiziksel sunucunun farkli uclari olabilir.
public sealed class TenantVeritabaniBootstrapper(MasterVeritabaniBaglami baglam, TimeProvider zaman)
{
    public const string HataKoduIsYok = "PRV_IS_YOK";
    public const string HataKoduIsTerminal = "PRV_IS_TERMINAL";
    public const string HataKoduMetadataYok = "PRV_METADATA_YOK";
    public const string HataKoduVeritabaniHatasi = "PRV_VERITABANI_HATASI";

    // Tenant DB'lerinin kanonik business semasi; tenant migration'lari tablolari buraya kurar.
    public const string TenantSemaAdi = "tup";

    public async Task<ProvisioningDurumu> CalistirAsync(
        Guid tenantId, string yonetimBaglantiDizesi, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(yonetimBaglantiDizesi);

        var isi = await baglam.Set<TenantProvisioningIsi>()
            .SingleOrDefaultAsync(kayit => kayit.TenantId == tenantId, cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(HataKoduIsYok);

        var simdi = zaman.GetUtcNow();
        switch (isi.Durum)
        {
            case ProvisioningDurumu.Tamamlandi:
                return isi.Durum; // idempotent: fiziksel kurulum daha once tamamlanmis
            case ProvisioningDurumu.Basarisiz or ProvisioningDurumu.IptalEdildi:
                throw new InvalidOperationException(HataKoduIsTerminal);
            case ProvisioningDurumu.Hatali:
                isi.TekrarKuyrugaAl(simdi);
                isi.CalistirmayaAl(simdi);
                break;
            case ProvisioningDurumu.Kuyrukta:
                isi.CalistirmayaAl(simdi);
                break;
            case ProvisioningDurumu.Calisiyor:
                // Codex P1 (TBP-65): claim yazilip worker dusturse is Calisiyor'da takilirdi.
                // Fiziksel adimlar idempotenttir; resume guvenlidir. Eszamanli ikinci calistirici
                // ayni fiziksel isi zararsiz tekrarlar; Tamamla yaziminda xmin concurrency
                // kaybedeni DbUpdateConcurrencyException ile fail-closed birakir. Sahiplik/lease
                // semantigi TBP-67/68'in worker katmanina aittir.
                break;
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            var metadata = await baglam.Set<TenantVeritabani>().AsNoTracking()
                .SingleOrDefaultAsync(kayit => kayit.TenantId == tenantId, cancellationToken)
                .ConfigureAwait(false);
            if (metadata?.Sunucu is null || metadata.Port is null || metadata.VeritabaniAdi is null)
            {
                isi.HataIleDusur(HataKoduMetadataYok, simdi);
            }
            else
            {
                await FizikselKurulumAsync(metadata.VeritabaniAdi, yonetimBaglantiDizesi, cancellationToken)
                    .ConfigureAwait(false);
                isi.Tamamla(simdi);
            }
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            isi.HataIleDusur(HataKoduVeritabaniHatasi, simdi);
        }

        await baglam.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return isi.Durum;
    }

    // CREATE DATABASE transaction icinde calisamaz; varlik kontrolu + 42P04 toleransi ile
    // crash-retry'lar idempotent kalir. veritabani_adi kolon kisitinda [a-z_][a-z0-9_]*
    // zorlandigindan double-quote ile yazmak guvenlidir.
    internal static async Task FizikselKurulumAsync(
        string veritabaniAdi, string yonetimBaglantiDizesi, CancellationToken cancellationToken)
    {
        await using (var yonetim = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi) { Database = "postgres" }.ConnectionString))
        {
            await yonetim.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var varlik = new NpgsqlCommand(
                "SELECT 1 FROM pg_database WHERE datname = @ad", yonetim);
            varlik.Parameters.AddWithValue("ad", veritabaniAdi);
            var varMi = await varlik.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) is not null;
            if (!varMi)
            {
                try
                {
                    await using var olustur = new NpgsqlCommand(
                        $"CREATE DATABASE \"{veritabaniAdi}\"", yonetim);
                    await olustur.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (PostgresException hata) when (hata.SqlState == PostgresErrorCodes.DuplicateDatabase)
                {
                }
            }
        }

        await using var tenant = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(yonetimBaglantiDizesi) { Database = veritabaniAdi }.ConnectionString);
        await tenant.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var sema = new NpgsqlCommand($"CREATE SCHEMA IF NOT EXISTS {TenantSemaAdi}", tenant);
        await sema.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
