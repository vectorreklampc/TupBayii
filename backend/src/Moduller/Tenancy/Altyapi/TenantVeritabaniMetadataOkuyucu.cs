using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// Host'a acik tek metadata okuma siniri. Master sahibi veya audit kimligiyle calismaz;
// baglam, hedef ve secret referansi yalniz Tenancy'nin dogrulanmis verisinden gelir.
public sealed class TenantVeritabaniMetadataSaglayicisi
{
    private readonly DbContextOptions<MasterVeritabaniBaglami> _secenekler;
    private readonly TenantVeritabaniSunucuIzinListesi _izinListesi;

    public TenantVeritabaniMetadataSaglayicisi(string baglantiDizesi, IEnumerable<string> izinliHedefler)
    {
        NpgsqlConnectionStringBuilder dize;
        try
        {
            dize = new NpgsqlConnectionStringBuilder(baglantiDizesi) { IncludeErrorDetail = false };
        }
        catch (ArgumentException)
        {
            throw new ArgumentException("Tenancy runtime baglantisi gecersiz.", nameof(baglantiDizesi));
        }

        if (!string.Equals(dize.Username, "tenancy_runtime", StringComparison.Ordinal))
            throw new ArgumentException("Tenancy runtime kimligi gecersiz.", nameof(baglantiDizesi));

        _izinListesi = new TenantVeritabaniSunucuIzinListesi(izinliHedefler);
        _secenekler = new DbContextOptionsBuilder<MasterVeritabaniBaglami>()
            .UseNpgsql(dize.ConnectionString).Options;
    }

    public async Task<TenantVeritabaniMetadatasi> OkuAsync(
        DogrulanmisTenantBaglami tenantBaglami, CancellationToken cancellationToken = default)
    {
        await using var baglam = new MasterVeritabaniBaglami(_secenekler);
        return await new TenantVeritabaniMetadataOkuyucu(baglam, _izinListesi)
            .OkuAsync(tenantBaglami, cancellationToken).ConfigureAwait(false);
    }
}

// TBP-60 / INV-TEN-003: provider cagrisindan once dogrulanmis tenant baglaminin Master metadata'sini okur ve
// dogrular. Satir yalniz baglamin TenantId'siyle secilir; raw tenant secicisi, endpoint, secret veya connection
// string alinmaz. Master kisitlarina guvenilmez, kurallar burada yeniden uygulanir ve kabul icin normallestirme yapilmaz.
internal sealed partial class TenantVeritabaniMetadataOkuyucu(
    MasterVeritabaniBaglami baglam,
    TenantVeritabaniSunucuIzinListesi izinListesi)
{
    internal async Task<TenantVeritabaniMetadatasi> OkuAsync(
        DogrulanmisTenantBaglami tenantBaglami,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantBaglami);

        var tenantId = tenantBaglami.TenantId;
        var satir = await baglam.Set<TenantVeritabani>()
            .AsNoTracking()
            .Where(veritabani => veritabani.TenantId == tenantId)
            .Select(veritabani => new TenantVeritabaniMetadataSatiri(
                veritabani.TenantId,
                veritabani.Sunucu,
                veritabani.Port,
                veritabani.VeritabaniAdi,
                veritabani.KullaniciAdi,
                veritabani.SecretReferansi))
            .SingleOrDefaultAsync(cancellationToken);

        return Dogrula(tenantBaglami, satir, izinListesi);
    }

    internal static TenantVeritabaniMetadatasi Dogrula(
        DogrulanmisTenantBaglami tenantBaglami,
        TenantVeritabaniMetadataSatiri? satir,
        TenantVeritabaniSunucuIzinListesi izinListesi)
    {
        ArgumentNullException.ThrowIfNull(tenantBaglami);
        ArgumentNullException.ThrowIfNull(izinListesi);

        if (satir is null)
        {
            throw new TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi.KayitYok);
        }

        if (satir.TenantId != tenantBaglami.TenantId)
        {
            throw new TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz);
        }

        if (satir is { Sunucu: null, Port: null, VeritabaniAdi: null, KullaniciAdi: null, SecretReferansi: null })
        {
            throw new TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi.MetadataYok);
        }

        if (satir is not
            {
                Sunucu: { } sunucu,
                Port: { } port and >= 1 and <= 65535,
                VeritabaniAdi: { } veritabaniAdi,
                KullaniciAdi: { } kullaniciAdi,
                SecretReferansi: { } secretReferansi,
            }
            || !KimlikAdiDeseni().IsMatch(veritabaniAdi)
            || !KimlikAdiDeseni().IsMatch(kullaniciAdi)
            || !string.Equals(secretReferansi, $"tenants/{tenantBaglami.TenantId:D}/db", StringComparison.Ordinal))
        {
            throw new TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi.MetadataGecersiz);
        }

        if (!izinListesi.IzinliMi(sunucu, port))
        {
            throw new TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi.SunucuIzinliDegil);
        }

        return new TenantVeritabaniMetadatasi(
            tenantBaglami.TenantId, sunucu, port, veritabaniAdi, kullaniciAdi, secretReferansi);
    }

    // ASCII kucuk harf PostgreSQL identifier'i, 1-63 bayt; \z sondaki satir sonunu da reddeder.
    [GeneratedRegex(@"\A[a-z_][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex KimlikAdiDeseni();
}

// Master'dan okunan ham satir; dogrulanmadan disari verilmez.
internal sealed class TenantVeritabaniMetadataSatiri(
    Guid tenantId,
    string? sunucu,
    int? port,
    string? veritabaniAdi,
    string? kullaniciAdi,
    string? secretReferansi)
{
    public Guid TenantId { get; } = tenantId;

    public string? Sunucu { get; } = sunucu;

    public int? Port { get; } = port;

    public string? VeritabaniAdi { get; } = veritabaniAdi;

    public string? KullaniciAdi { get; } = kullaniciAdi;

    public string? SecretReferansi { get; } = secretReferansi;
}

// Dogrulanmis baglanti metadata'si; parola veya connection string tasimaz. Varsayilan ToString deger yazmaz.
public sealed class TenantVeritabaniMetadatasi
{
    internal TenantVeritabaniMetadatasi(
        Guid tenantId,
        string sunucu,
        int port,
        string veritabaniAdi,
        string kullaniciAdi,
        string secretReferansi)
    {
        TenantId = tenantId;
        Sunucu = sunucu;
        Port = port;
        VeritabaniAdi = veritabaniAdi;
        KullaniciAdi = kullaniciAdi;
        SecretReferansi = secretReferansi;
    }

    public Guid TenantId { get; }

    public string Sunucu { get; }

    public int Port { get; }

    public string VeritabaniAdi { get; }

    public string KullaniciAdi { get; }

    public string SecretReferansi { get; }
}

public enum TenantVeritabaniMetadataHataSinifi
{
    KayitYok,
    MetadataYok,
    MetadataGecersiz,
    SunucuIzinliDegil,
}

// Mesaj yalniz sabit siniftan uretilir; sunucu, secret referansi, kullanici veya tenant kimligi tasimaz.
#pragma warning disable CA1032, CA1064 // Serbest mesajli kurucular deger sizdirabilir; tip Tenancy disina acilmaz.
public sealed class TenantVeritabaniMetadataHatasi(TenantVeritabaniMetadataHataSinifi sinif)
    : InvalidOperationException($"Tenant veritabani metadata'si kullanilamaz: {sinif}.")
#pragma warning restore CA1032, CA1064
{
    public TenantVeritabaniMetadataHataSinifi Sinif { get; } = sinif;
}
