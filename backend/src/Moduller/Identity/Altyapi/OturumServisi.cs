using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using TupBayiProje.Moduller.Identity.Domain;
using TupBayiProje.Moduller.Identity.Sozlesmeler;
using TupBayiProje.Moduller.Tenancy.Sozlesmeler;

namespace TupBayiProje.Moduller.Identity.Altyapi;

public sealed record AcilanOturum(Guid OturumId, string Belirtec, DateTimeOffset SonaErmeZamani);

public sealed record OturumOzeti(Guid OturumId, DateTimeOffset BaslangicZamani, DateTimeOffset SonaErmeZamani, bool MevcutMu);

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
        if (kullanici is null || hak is null || kullanici.PasiflestirmeZamani is not null)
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
        // Parola ozeti de kosuldur: dogrulama beklerken parola degistiyse eski parolayla oturum acilmaz.
        // Kosullu UPDATE satiri kilitler; sifirlama ve oturum kaydi ayni islemde birlikte commit edilir.
        var kendiKilidi = hak.Value.KurulanKilit;
        var dogrulananOzet = kullanici.ParolaOzeti;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var sifirlanan = await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullanici.Id
                && k.PasiflestirmeZamani == null
                && k.ParolaOzeti == dogrulananOzet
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

    // Iptal edilmemis ve suresi dolmamis oturum; aksi halde null. Tenant kaydinin varligi burada denetlenmez:
    // request tenant baglamini tek sorumlu Tenancy resolver'i (OturumTenantBaglamiCozucusu) Master kaydindan kurar,
    // cozulemezse kimlik dogrulama fail-closed reddedilir.
    public async Task<DogrulanmisOturum?> DogrulaAsync(string belirtec, CancellationToken cancellationToken)
    {
        if (belirtec.Length != BelirtecMetinUzunlugu || !Base64Url.IsValid(belirtec))
        {
            return null;
        }

        var ozet = KullaniciOturumu.BelirtecOzetiHesapla(belirtec);
        var simdi = saat.GetUtcNow();
        return await (
                from o in baglam.Set<KullaniciOturumu>()
                join k in baglam.Set<Kullanici>() on o.KullaniciId equals k.Id
                where o.BelirtecOzeti == ozet && o.IptalZamani == null && o.SonaErmeZamani > simdi
                    && k.PasiflestirmeZamani == null
                select new DogrulanmisOturum(o.Id, k.Id, k.TenantId, o.SonaErmeZamani))
            .SingleOrDefaultAsync(cancellationToken);
    }

    // TBP-79 kullanici revoke yayilimi: pasifleştirme ve acik tum oturumlarin iptali tek islemde.
    // IptalZamani denetlenebilir kalsin diye oturumlar DogrulaAsync filtresine değil fiziksel iptale
    // dayanir; DogrulaAsync'teki pasif kontrolu es zamanli acilmis oturumlari da yakalar.
    public async Task<DateTimeOffset?> KullaniciPasiflestirAsync(Guid kullaniciId, CancellationToken cancellationToken)
    {
        if (kullaniciId == Guid.Empty)
        {
            throw new ArgumentException("Kullanici kimligi bos olamaz.", nameof(kullaniciId));
        }

        var simdi = saat.GetUtcNow();
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullaniciId && k.PasiflestirmeZamani == null)
            .ExecuteUpdateAsync(ayar => ayar.SetProperty(k => k.PasiflestirmeZamani, simdi), cancellationToken);
        await baglam.Set<KullaniciOturumu>()
            .Where(o => o.KullaniciId == kullaniciId && o.IptalZamani == null)
            .ExecuteUpdateAsync(
                ayar => ayar.SetProperty(
                    o => o.IptalZamani,
                    o => o.BaslangicZamani > simdi ? o.BaslangicZamani : simdi),
                cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullaniciId)
            .Select(k => k.PasiflestirmeZamani)
            .SingleOrDefaultAsync(cancellationToken);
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

    // Mevcut parola dogrulanmadan degisiklik yapilmaz; hatali mevcut parola da oturum sahibine null doner
    // (hesap zaten kimliyi dogrulanmis olsa da eski parola bilmeyen ele gecirilmis oturum degisiklik yapamaz).
    // TBP-80 abuse: mevcut parola dogrulamasi GirisYapAsync ile ayni atomik deneme hakkini tuketir; calinmis
    // oturumla parola sozlugu denenirse hesap AzamiBasarisizGiris'te kilitlenir (sayac login ile ortak).
    // Basarili degisiklik sayac/kilidi sifirlayip cagiran oturum haric tum acik oturumlari tek islemde iptal eder.
    public async Task<DateTimeOffset?> ParolaDegistirAsync(
        DogrulanmisOturum cagiran, string mevcutParola, string yeniParola, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cagiran);

        var kullanici = await baglam.Set<Kullanici>()
            .SingleOrDefaultAsync(k => k.Id == cagiran.KullaniciId, cancellationToken);
        var simdi = saat.GetUtcNow();
        var hak = kullanici is null || kullanici.PasiflestirmeZamani is not null
            ? null
            : await DenemeHakkiAyirAsync(kullanici.Id, simdi, cancellationToken);
        if (hak is null || !kullanici!.ParolaDogrula(mevcutParola))
        {
            return null;
        }

        // GirisYapAsync ile ayni kosullu sifirlama + parola ozeti korumasi: dogrulama beklerken es zamanli
        // denemeler kilidi kurmussa kilit korunur ve degisiklik reddedilir; baska bir istek parolayi once
        // degistirdiyse ozet eslesmez ve bu istek eski parolayla ikinci kez degisiklik yapamaz.
        // Pasifleştirme yarisi da degisikligi durdurur.
        var kendiKilidi = hak.Value.KurulanKilit;
        var dogrulananOzet = kullanici.ParolaOzeti;
        await using var islem = await baglam.Database.BeginTransactionAsync(cancellationToken);
        var sifirlanan = await baglam.Set<Kullanici>()
            .Where(k => k.Id == kullanici.Id
                && k.PasiflestirmeZamani == null
                && k.ParolaOzeti == dogrulananOzet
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

        kullanici.ParolaDegistir(yeniParola);
        await baglam.Set<KullaniciOturumu>()
            .Where(o => o.KullaniciId == kullanici.Id
                && o.Id != cagiran.OturumId
                && o.IptalZamani == null
                && o.SonaErmeZamani > simdi)
            .ExecuteUpdateAsync(ayar => ayar.SetProperty(o => o.IptalZamani, simdi), cancellationToken);
        await baglam.SaveChangesAsync(cancellationToken);
        await islem.CommitAsync(cancellationToken);

        return simdi;
    }

    // Cagiranin acik (iptal edilmemis, suresi dolmamis) oturumlari; DELETE {oturumId} bu listeyle anlam kazanir.
    public async Task<(IReadOnlyList<OturumOzeti> Kayitlar, int ToplamKayit)> OturumlariListeleAsync(
        DogrulanmisOturum cagiran, int sayfa, int sayfaBoyutu, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cagiran);

        var simdi = saat.GetUtcNow();
        var sorgu = baglam.Set<KullaniciOturumu>()
            .AsNoTracking()
            .Where(o => o.KullaniciId == cagiran.KullaniciId && o.IptalZamani == null && o.SonaErmeZamani > simdi);

        var toplam = await sorgu.CountAsync(cancellationToken);
        // int.MaxValue yakininda sayfa: offset tasma uretmesin, bos sayfa doner.
        var atlama = (int)Math.Min(int.MaxValue, (long)(sayfa - 1) * sayfaBoyutu);
        var kayitlar = await sorgu
            .OrderByDescending(o => o.BaslangicZamani)
            .Skip(atlama)
            .Take(sayfaBoyutu)
            .Select(o => new OturumOzeti(o.Id, o.BaslangicZamani, o.SonaErmeZamani, o.Id == cagiran.OturumId))
            .ToListAsync(cancellationToken);

        return (kayitlar, toplam);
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
