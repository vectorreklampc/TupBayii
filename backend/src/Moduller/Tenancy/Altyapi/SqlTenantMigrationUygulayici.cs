using System.Text.RegularExpressions;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-86 / ADR-016: ITenantMigrationUygulayici'nin somut hali. Modullerin beyan ettigi
// SQL adimlarini (TenantMigrationAdimi) hedef surume kadar sirayla, her adimi kendi
// transaction'inda, idempotent uygular. Uygulanan surumler tup.__tenant_migration_gecmisi
// tablosunda tutulur; claim sonrasi dusen worker'in tekrar kosumu ayni adimlari atlar.
// Baglanti dizesi secret icerir; hata mesajlarina yazilmaz.
public sealed partial class SqlTenantMigrationUygulayici : ITenantMigrationUygulayici
{
    // TenantVeritabaniBootstrapper.TenantSemaAdi ile ayni sabit: tenant business tablolari
    // tup semasinda kurulur (TBP-65 ara karari).
    public const string SemaAdi = "tup";
    public const string GecmisTablosu = "__tenant_migration_gecmisi";

    private readonly TenantMigrationAdimi[] _adimlar;

    public SqlTenantMigrationUygulayici(IReadOnlyList<TenantMigrationAdimi> adimlar)
    {
        ArgumentNullException.ThrowIfNull(adimlar);

        var gorulen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var adim in adimlar)
        {
            ArgumentNullException.ThrowIfNull(adim);
            if (adim.SurumId.Length > MaxSurumIdUzunlugu || !SurumIdDeseni().IsMatch(adim.SurumId))
            {
                throw new ArgumentException(
                    $"TENANT_MIG_SURUM_GECERSIZ: {adim.SurumId} kanonik yyyyMMddHHmmss_Ad biciminde degil.", nameof(adimlar));
            }

            if (!gorulen.Add(adim.SurumId))
            {
                throw new ArgumentException(
                    $"TENANT_MIG_SURUM_TEKRAR: {adim.SurumId} katalogda birden fazla tanimli.", nameof(adimlar));
            }
        }

        // Ordinal katalog forward-only kuralinin temelidir; beyan sirasi bozuksa sessizce
        // duzeltmek yerine erken reddedilir.
        _adimlar = adimlar.ToArray();
        Array.Sort(_adimlar, (a, b) => string.CompareOrdinal(a.SurumId, b.SurumId));
    }

    public async Task UygulaAsync(
        string tenantBaglantiDizesi, string hedefSurumId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantBaglantiDizesi);
        ArgumentException.ThrowIfNullOrWhiteSpace(hedefSurumId);

        var hedefIndeks = Array.FindIndex(
            _adimlar, adim => string.Equals(adim.SurumId, hedefSurumId, StringComparison.Ordinal));
        if (hedefIndeks < 0)
        {
            throw new InvalidOperationException(
                $"TENANT_MIG_HEDEF_BILINMIYOR: {hedefSurumId} tenant migration katalogunda yok.");
        }

        // Migration tek seferliktir; havuz kirasina degil kendi kisa omurlu data source'una gider.
        await using var dataSource = NpgsqlDataSource.Create(
            new NpgsqlConnectionStringBuilder(tenantBaglantiDizesi) { Pooling = false });
        await using var baglanti = await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        await CalistirAsync(
            baglanti, $"CREATE SCHEMA IF NOT EXISTS {SemaAdi}", cancellationToken).ConfigureAwait(false);
        await CalistirAsync(
            baglanti,
            $"CREATE TABLE IF NOT EXISTS {SemaAdi}.{GecmisTablosu} (" +
            "surum_id varchar(128) PRIMARY KEY, " +
            "uygulama_zamani timestamptz NOT NULL)",
            cancellationToken).ConfigureAwait(false);

        var uygulanan = new HashSet<string>(StringComparer.Ordinal);
        await using (var oku = new NpgsqlCommand(
            $"SELECT surum_id FROM {SemaAdi}.{GecmisTablosu}", baglanti))
        await using (var satir = await oku.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await satir.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                uygulanan.Add(satir.GetString(0));
            }
        }

        if (uygulanan.Count > 0
            && string.CompareOrdinal(uygulanan.Max(StringComparer.Ordinal), hedefSurumId) > 0)
        {
            throw new InvalidOperationException(
                $"TENANT_MIG_SURUM_GERI: hedef {hedefSurumId} uygulanmis en yeni surumden geride.");
        }

        for (var i = 0; i <= hedefIndeks; i++)
        {
            var adim = _adimlar[i];
            if (!uygulanan.Add(adim.SurumId))
            {
                continue;
            }

            await using var transaction = await baglanti.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            foreach (var sql in adim.SqlKomutlari)
            {
                await CalistirAsync(baglanti, sql, cancellationToken, transaction).ConfigureAwait(false);
            }

            await CalistirAsync(
                baglanti,
                $"INSERT INTO {SemaAdi}.{GecmisTablosu} (surum_id, uygulama_zamani) " +
                $"VALUES ('{adim.SurumId}', now() at time zone 'utc')",
                cancellationToken, transaction).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task CalistirAsync(
        NpgsqlConnection baglanti, string sql, CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await using var komut = new NpgsqlCommand(sql, baglanti, transaction);
        await komut.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // Tenancy.Domain SurumKimligiDogrulayici ile ayni kanonik kalip; Domain ic-bileseni
    // buradan gorunemedigi icin kural bu sinirda tekrar uygulanir.
    private const int MaxSurumIdUzunlugu = 128;

    [GeneratedRegex(@"^\d{14}_[A-Za-z][A-Za-z0-9_]*$", RegexOptions.CultureInvariant)]
    private static partial Regex SurumIdDeseni();
}
