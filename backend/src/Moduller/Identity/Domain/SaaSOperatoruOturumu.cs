using System.Buffers.Text;
using System.Security.Cryptography;

namespace TupBayiProje.Moduller.Identity.Domain;

// SOT-IDN-001: operator session ve revoke state. KullaniciOturumu ile ayni model:
// opak belirtec yalniz ozetiyle saklanir, iptal kalicidir ve ilk iptal zamani korunur.
public sealed class SaaSOperatoruOturumu
{
    public const int BelirtecOzetiUzunlugu = KullaniciOturumu.BelirtecOzetiUzunlugu;
    private const int BelirtecUzunlugu = 32;

    private SaaSOperatoruOturumu(
        Guid id, Guid operatorId, byte[] belirtecOzeti, DateTimeOffset baslangicZamani, DateTimeOffset sonaErmeZamani)
    {
        Id = id;
        OperatorId = operatorId;
        BelirtecOzeti = belirtecOzeti;
        BaslangicZamani = baslangicZamani;
        SonaErmeZamani = sonaErmeZamani;
    }

    public Guid Id { get; private set; }

    public Guid OperatorId { get; private set; }

#pragma warning disable CA1819 // EF Core bytea eslemesi; dizi disari kopyalanmadan yalniz karsilastirma icin okunur.
    public byte[] BelirtecOzeti { get; private set; }
#pragma warning restore CA1819

    public DateTimeOffset BaslangicZamani { get; private set; }

    public DateTimeOffset SonaErmeZamani { get; private set; }

    public DateTimeOffset? IptalZamani { get; private set; }

    public static (SaaSOperatoruOturumu Oturum, string Belirtec) Baslat(Guid operatorId, DateTimeOffset simdi, TimeSpan omur)
    {
        if (operatorId == Guid.Empty)
        {
            throw new ArgumentException("Operator kimligi bos olamaz.", nameof(operatorId));
        }

        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(omur, TimeSpan.Zero);

        var belirtec = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(BelirtecUzunlugu));
        var baslangic = simdi.ToUniversalTime();
        var oturum = new SaaSOperatoruOturumu(
            Guid.CreateVersion7(), operatorId, BelirtecOzetiHesapla(belirtec), baslangic, baslangic + omur);

        return (oturum, belirtec);
    }

    public static byte[] BelirtecOzetiHesapla(string belirtec) =>
        KullaniciOturumu.BelirtecOzetiHesapla(belirtec);

    public bool GecerliMi(DateTimeOffset simdi) => IptalZamani is null && simdi < SonaErmeZamani;

    public void IptalEt(DateTimeOffset simdi) => IptalZamani ??= simdi.ToUniversalTime();
}
