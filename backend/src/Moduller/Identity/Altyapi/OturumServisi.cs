using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Identity.Altyapi;

public sealed record AcilanOturum(Guid OturumId, string Belirtec, DateTimeOffset SonaErmeZamani);

// Tenant kimligi yalniz dogrulanmis Identity kaydindan sunucuda turetilir (TBP-249 yorum 11167).
public sealed record DogrulanmisOturum(Guid OturumId, Guid KullaniciId, Guid TenantId, DateTimeOffset SonaErmeZamani);

// SOT-IDN-001 R0.1 pilot login/logout/revoke. Her ret nedeni cagirana ayni null sonucla doner;
// parola, belirtec veya kullanici adi loglanmaz ve hata mesajina konmaz.
public sealed class OturumServisi(
    IdentityMasterVeritabaniBaglami baglam,
    ITenantKaydiDogrulayici tenantDogrulayici,
    TimeProvider saat)
{
    public static readonly TimeSpan OturumOmru = TimeSpan.FromHours(8);

    // Base64Url(32 bayt) = 43 karakter; KullaniciOturumu.Baslat bu bicimi uretir.
    private const int BelirtecMetinUzunlugu = 43;

    // Bulunmayan veya kilitli kullanicida da bir PBKDF2 dogrulamasi yapilir; yanit suresi hesap varligini sizdirmaz.
    private static readonly Lazy<string> SahteParolaOzeti =
        new(() => ParolaOzetleyici.Ozetle(Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32))));

    public async Task<AcilanOturum?> GirisYapAsync(string kullaniciAdi, string parola, CancellationToken cancellationToken)
    {
        var kullanici = await KullaniciBulAsync(kullaniciAdi, cancellationToken);
        var simdi = saat.GetUtcNow();
        var hak = kullanici is null ? null : await DenemeHakkiAyirAsync(kullanici.Id, simdi, cancellationToken);
        if (kullanici is null || hak is null)
        {
            ParolaOzetleyici.Dogrula(parola, SahteParolaOzeti.Value);
            return null;
        }

        if (!kullanici.ParolaDogrula(parola)
            || !await tenantDogrulayici.TenantKaydiVarMiAsync(kullanici.TenantId, cancellationToken))
        {
            return null;
        }

        // Dogrulamalar beklerken es zamanli hatali denemeler kilit kurmus olabilir. Sifirlama yalniz hesap hala
        // kilitsizse ya da kilit bu girisin kendi son hakkiysa yapilir; aksi halde kilit korunur, oturum acilmaz.
        // Kosullu UPDATE satiri kilitler; sifirlama ve oturum kaydi ayni islemde birlikte commit edilir.
        var kendiKilidi = hak.Value.KurulanKilit;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var sifirlanan = await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullanici.Id
                && (k.GirisKilidiBitisZamani == null
                    || k.GirisKilidiBitisZamani <= simdi
                    || (kendiKilidi != null && k.GirisKilidiBitisZamani == kendiKilidi)))
            .ExecuteUpdateAsync(
                ayar => ayar
                    .SetProperty(k => k.BasarisizGirisSayisi, 0)
                    .SetProperty(k => k.GirisKilidiBitisZamani, (DateTimeOffset?)null),
                cancellationToken);
        if (sifirlanan != 1)
        {
            return null;
        }

        var (oturum, belirtec) = KullaniciOturumu.Baslat(kullanici.Id, simdi, OturumOmru);
        baglam.Add(oturum);
        await baglam.SaveChangesAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return new AcilanOturum(oturum.Id, belirtec, oturum.SonaErmeZamani);
    }

    // Iptal edilmemis, suresi dolmamis ve tenant kaydi hala var olan oturum; aksi halde null.
    public async Task<DogrulanmisOturum?> DogrulaAsync(string belirtec, CancellationToken cancellationToken)
    {
        if (belirtec.Length != BelirtecMetinUzunlugu || !Base64Url.IsValid(belirtec))
        {
            return null;
        }

        var ozet = KullaniciOturumu.BelirtecOzetiHesapla(belirtec);
        var simdi = saat.GetUtcNow();
        var oturum = await (
                from o in baglam.Set<KullaniciOturumu>()
                join k in baglam.Set<Kullanici>() on o.KullaniciId equals k.Id
                where o.BelirtecOzeti == ozet && o.IptalZamani == null && o.SonaErmeZamani > simdi
                select new DogrulanmisOturum(o.Id, k.Id, k.TenantId, o.SonaErmeZamani))
            .SingleOrDefaultAsync(cancellationToken);

        return oturum is not null && await tenantDogrulayici.TenantKaydiVarMiAsync(oturum.TenantId, cancellationToken)
            ? oturum
            : null;
    }

    // Pilot kapsami: rol/scope gelene kadar yalniz cagiranin kendi oturumlari sonlandirilabilir; baska kullanici
    // veya tenant oturumu bulunmayanla ayirt edilemez (null). Ilk iptal zamani korunur, tekrar cagri ek etki uretmez.
    public async Task<DateTimeOffset?> SonlandirAsync(
        DogrulanmisOturum cagiran, Guid oturumId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cagiran);

        var simdi = saat.GetUtcNow();
        var hedef = baglam.Set<KullaniciOturumu>().Where(o => o.Id == oturumId && o.KullaniciId == cagiran.KullaniciId);
        await hedef
            .Where(o => o.IptalZamani == null)
            .ExecuteUpdateAsync(
                ayar => ayar.SetProperty(
                    o => o.IptalZamani,
                    o => o.BaslangicZamani > simdi ? o.BaslangicZamani : simdi),
                cancellationToken);

        return await hedef.Select(o => o.IptalZamani).SingleOrDefaultAsync(cancellationToken);
    }

    private async Task<Kullanici?> KullaniciBulAsync(string kullaniciAdi, CancellationToken cancellationToken)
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

        return await baglam.Set<Kullanici>().AsNoTracking().SingleOrDefaultAsync(k => k.KullaniciAdi == normal, cancellationToken);
    }

    // Parola dogrulamasindan once tek atomik UPDATE ile deneme hakki ayrilir: kilit penceresinde, es zamanli
    // isteklerde bile en fazla AzamiBasarisizGiris dogrulama yapilir. Son hak kilidi baslatir; basarili giris
    // sayaci ve kilidi sifirlar. Suresi dolmus kilitte sayac yeniden baslar.
    // Hak ayrilmadiysa null; ayrildiysa bu ayirmanin kurdugu kilit bitisi (kurmadiysa KurulanKilit null). Ayni
    // islemde satir kilitliyken geri okunur; boylece basarili giris kendi kilidini es zamanli kurulan kilitten ayirt eder.
    private async Task<AyrilanHak?> DenemeHakkiAyirAsync(Guid kullaniciId, DateTimeOffset simdi, CancellationToken cancellationToken)
    {
        var kilitBitis = simdi + Kullanici.GirisKilidiSuresi;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var ayrilan = await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullaniciId && (k.GirisKilidiBitisZamani == null || k.GirisKilidiBitisZamani <= simdi))
            .ExecuteUpdateAsync(
                ayar => ayar
                    .SetProperty(
                        k => k.BasarisizGirisSayisi,
                        k => k.GirisKilidiBitisZamani == null ? k.BasarisizGirisSayisi + 1 : 1)
                    .SetProperty(
                        k => k.GirisKilidiBitisZamani,
                        k => (k.GirisKilidiBitisZamani == null ? k.BasarisizGirisSayisi + 1 : 1) >= Kullanici.AzamiBasarisizGiris
                            ? kilitBitis
                            : (DateTimeOffset?)null),
                cancellationToken);
        if (ayrilan != 1)
        {
            return null;
        }

        var kurulanKilit = await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullaniciId)
            .Select(k => k.GirisKilidiBitisZamani)
            .SingleAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);
        return new AyrilanHak(kurulanKilit);
    }

    private readonly record struct AyrilanHak(DateTimeOffset? KurulanKilit);
}
