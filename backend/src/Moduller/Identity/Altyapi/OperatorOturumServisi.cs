using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Identity.Sozlesmeler;

namespace TupBayiProje.Moduller.Identity.Altyapi;

public sealed record AcilanOperatorOturumu(Guid OturumId, string Belirtec, DateTimeOffset SonaErmeZamani);

// SOT-IDN-001 (2026-12-11 insan karari): control-plane operator login/logout. OturumServisi ile
// ayni kurallar; tenant dogrulamasi yok — operator'un tenant bagi yoktur. Pasif operator'un
// oturumlari dogrulamada da reddedilir (pasifleştirme tum oturumlari kapatir).
public sealed class OperatorOturumServisi(
    IdentityMasterVeritabaniBaglami baglam,
    TimeProvider saat)
{
    public static readonly TimeSpan OturumOmru = TimeSpan.FromHours(8);

    // Base64Url(32 bayt) = 43 karakter; SaaSOperatoruOturumu.Baslat bu bicimi uretir.
    private const int BelirtecMetinUzunlugu = 43;

    // Bulunmayan veya kilitli operatörde de bir PBKDF2 dogrulamasi yapilir; yanit suresi hesap varligini sizdirmaz.
    private static readonly Lazy<string> SahteParolaOzeti =
        new(() => ParolaOzetleyici.Ozetle(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))));

    public async Task<AcilanOperatorOturumu?> GirisYapAsync(string kullaniciAdi, string parola, CancellationToken cancellationToken)
    {
        var operatoru = await OperatorBulAsync(kullaniciAdi, cancellationToken);
        var simdi = saat.GetUtcNow();
        var hak = operatoru is null ? null : await DenemeHakkiAyirAsync(operatoru.Id, simdi, cancellationToken);
        if (operatoru is null || hak is null || operatoru.PasiflestirmeZamani is not null)
        {
            ParolaOzetleyici.Dogrula(parola, SahteParolaOzeti.Value);
            return null;
        }

        if (!operatoru.ParolaDogrula(parola))
        {
            return null;
        }

        // OturumServisi ile ayni yaris korumasi: sifirlama yalniz hesap hala kilitsizse (ya da kilit
        // bu girisin kendi son hakkiysa) yapilir; sifirlama ve oturum kaydi tek islemde commit edilir.
        var kendiKilidi = hak.Value.KurulanKilit;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var sifirlanan = await baglam.Set<SaaSOperatoru>()
            .Where(o => o.Id == operatoru.Id
                && (o.GirisKilidiBitisZamani == null
                    || o.GirisKilidiBitisZamani <= simdi
                    || (kendiKilidi != null && o.GirisKilidiBitisZamani == kendiKilidi)))
            .ExecuteUpdateAsync(
                ayar => ayar
                    .SetProperty(o => o.BasarisizGirisSayisi, 0)
                    .SetProperty(o => o.GirisKilidiBitisZamani, (DateTimeOffset?)null),
                cancellationToken);
        if (sifirlanan != 1)
        {
            return null;
        }

        var (oturum, belirtec) = SaaSOperatoruOturumu.Baslat(operatoru.Id, simdi, OturumOmru);
        baglam.Add(oturum);
        await baglam.SaveChangesAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return new AcilanOperatorOturumu(oturum.Id, belirtec, oturum.SonaErmeZamani);
    }

    // Iptal edilmemis, suresi dolmamis oturum ve pasifleştirilmemis operator; aksi halde null.
    public async Task<DogrulanmisOperator?> DogrulaAsync(string belirtec, CancellationToken cancellationToken)
    {
        if (belirtec.Length != BelirtecMetinUzunlugu || !Base64Url.IsValid(belirtec))
        {
            return null;
        }

        var ozet = SaaSOperatoruOturumu.BelirtecOzetiHesapla(belirtec);
        var simdi = saat.GetUtcNow();
        return await (
                from o in baglam.Set<SaaSOperatoruOturumu>()
                join op in baglam.Set<SaaSOperatoru>() on o.OperatorId equals op.Id
                where o.BelirtecOzeti == ozet && o.IptalZamani == null && o.SonaErmeZamani > simdi
                    && op.PasiflestirmeZamani == null
                select new DogrulanmisOperator(op.Id, o.Id, o.SonaErmeZamani))
            .SingleOrDefaultAsync(cancellationToken);
    }

    // Pilot kapsami: yalniz cagiranin kendi oturumlari sonlandirilabilir; ilk iptal zamani korunur.
    public async Task<DateTimeOffset?> SonlandirAsync(
        DogrulanmisOperator cagiran, Guid oturumId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cagiran);

        var simdi = saat.GetUtcNow();
        var hedef = baglam.Set<SaaSOperatoruOturumu>()
            .Where(o => o.Id == oturumId && o.OperatorId == cagiran.OperatorId);
        await hedef
            .Where(o => o.IptalZamani == null)
            .ExecuteUpdateAsync(
                ayar => ayar.SetProperty(
                    o => o.IptalZamani,
                    o => o.BaslangicZamani > simdi ? o.BaslangicZamani : simdi),
                cancellationToken);

        return await hedef.Select(o => o.IptalZamani).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<SaaSOperatoru?> OperatorBulAsync(string kullaniciAdi, CancellationToken cancellationToken)
    {
        string normal;
        try
        {
            normal = Kullanici.KullaniciAdiNormallestir(kullaniciAdi);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return await baglam.Set<SaaSOperatoru>()
            .AsNoTracking()
            .SingleOrDefaultAsync(o => o.KullaniciAdi == normal, cancellationToken);
    }

    // OturumServisi.DenemeHakkiAyirAsync ile ayni atomik hak mekanigi; operator tablosu uzerinde.
    private async Task<AyrilanHak?> DenemeHakkiAyirAsync(Guid operatorId, DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        var kilitBitis = simdi + SaaSOperatoru.GirisKilidiSuresi;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var ayrilan = await baglam.Set<SaaSOperatoru>()
            .Where(o => o.Id == operatorId && (o.GirisKilidiBitisZamani == null || o.GirisKilidiBitisZamani <= simdi))
            .ExecuteUpdateAsync(
                ayar => ayar
                    .SetProperty(
                        o => o.BasarisizGirisSayisi,
                        o => o.GirisKilidiBitisZamani == null ? o.BasarisizGirisSayisi + 1 : 1)
                    .SetProperty(
                        o => o.GirisKilidiBitisZamani,
                        o => (o.GirisKilidiBitisZamani == null ? o.BasarisizGirisSayisi + 1 : 1) >= SaaSOperatoru.AzamiBasarisizGiris
                            ? kilitBitis
                            : (DateTimeOffset?)null),
                cancellationToken);
        if (ayrilan != 1)
        {
            return null;
        }

        var kurulanKilit = await baglam.Set<SaaSOperatoru>()
            .Where(o => o.Id == operatorId)
            .Select(o => o.GirisKilidiBitisZamani)
            .SingleAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);
        return new AyrilanHak(kurulanKilit);
    }

    private readonly record struct AyrilanHak(DateTimeOffset? KurulanKilit);
}
