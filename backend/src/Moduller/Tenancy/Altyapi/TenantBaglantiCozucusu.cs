using Npgsql;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// TBP-62 / ADR-015 / INV-TEN-003: server-side TenantConnectionResolver. Dogrulanmis tenant
// baglaminin fiziksel tenant DB baglantisini kurar; request kodu connection string secemez ve
// secret istemciye cikmaz. Metadata ve secret her cagri icin server-side cozulur (rotation
// aninda yeni dize ile yeni data source acilir); data source bounded onbellekten kiralanir.
public sealed class TenantBaglantiCozucusu(
    TenantVeritabaniMetadataSaglayicisi metadata,
    ITenantVeritabaniParolaOkuyucu parolaOkuyucu,
    TenantVeritabaniDataSourceOnbellegi onbellek,
    int maxHavuzBoyutu)
{
    // TBP-63: client-side baglanti butcesi = onbellek kapasitesi x maxHavuzBoyutu; bu carpim
    // ortamin connection butcesine sigmalidir (PgBouncer onunde server butcesi ayri yonetilir).
    private readonly int _maxHavuzBoyutu = maxHavuzBoyutu > 0
        ? maxHavuzBoyutu
        : throw new ArgumentOutOfRangeException(nameof(maxHavuzBoyutu));

    public async ValueTask<TenantVeritabaniDataSourceKiralama> CozAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantBaglami);

        var veritabaniMetadatasi = await metadata.OkuAsync(tenantBaglami, cancellationToken).ConfigureAwait(false);
        var parola = await parolaOkuyucu.OkuAsync(tenantBaglami, cancellationToken).ConfigureAwait(false);
        return await onbellek
            .KiralaAsync(
                tenantBaglami.TenantId, BaglantiDizesiKur(veritabaniMetadatasi, parola, _maxHavuzBoyutu), cancellationToken)
            .ConfigureAwait(false);
    }

    // ADR-015 PoC matrisi: Pooling=true, No Reset On Close=true, Multiplexing=false zorunludur.
    // Donen dize secret icerir; hata mesajlarina, loglara veya yanit govdesine yazilmaz.
    internal static string BaglantiDizesiKur(
        TenantVeritabaniMetadatasi metadata, TenantVeritabaniParolasi parola, int maxHavuzBoyutu) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = metadata.Sunucu,
            Port = metadata.Port,
            Database = metadata.VeritabaniAdi,
            Username = metadata.KullaniciAdi,
            Password = parola.Deger,
            Pooling = true,
            MaxPoolSize = maxHavuzBoyutu,
            NoResetOnClose = true,
            Multiplexing = false,
            IncludeErrorDetail = false,
        }.ConnectionString;
}
