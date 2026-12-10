using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace TupBayiProje.Moduller.Identity.Domain;

// SOT-IDN-001: session ve revoke state. Opak belirtec yalniz istemciye bir kez verilir;
// sunucuda yalniz SHA-256 ozeti tutulur. Iptal kalicidir ve ilk iptal zamani korunur.
public sealed class KullaniciOturumu
{
    public const int BelirtecOzetiUzunlugu = 32;
    private const int BelirtecUzunlugu = 32;

    private KullaniciOturumu(Guid id, Guid kullaniciId, byte[] belirtecOzeti, DateTimeOffset baslangicZamani, DateTimeOffset sonaErmeZamani)
    {
        Id = id;
        KullaniciId = kullaniciId;
        BelirtecOzeti = belirtecOzeti;
        BaslangicZamani = baslangicZamani;
        SonaErmeZamani = sonaErmeZamani;
    }

    public Guid Id { get; private set; }

    public Guid KullaniciId { get; private set; }

#pragma warning disable CA1819 // EF Core bytea eslemesi; dizi disari kopyalanmadan yalniz karsilastirma icin okunur.
    public byte[] BelirtecOzeti { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset BaslangicZamani { get; private set; }

    public DateTimeOffset SonaErmeZamani { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public static (KullaniciOturumu Oturum, string Belirtec) Baslat(Guid kullaniciId, DateTimeOffset simdi, TimeSpan omur)
    {
        if (kullaniciId == Guid.Empty)
        {
            throw new ArgumentException("Kullanici kimligi bos olamaz.", nameof(kullaniciId));
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(omur, TimeSpan.Zero);

        var belirtec = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(BelirtecUzunlugu));
        var baslangic = simdi.ToUniversalTime();
        var oturum = new KullaniciOturumu(Guid.CreateVersion7(), kullaniciId, BelirtecOzetiHesapla(belirtec), baslangic, baslangic + omur);

        return (oturum, belirtec);
    }

    public static byte[] BelirtecOzetiHesapla(string belirtec)
    {
        ArgumentNullException.ThrowIfNull(belirtec);

        return SHA256.HashData(Encoding.UTF8.GetBytes(belirtec));
    }

    public bool GecerliMi(DateTimeOffset simdi) => IptalZamani is null && simdi < SonaErmeZamani;

    public void IptalEt(DateTimeOffset simdi) => IptalZamani ??= simdi.ToUniversalTime();
}
