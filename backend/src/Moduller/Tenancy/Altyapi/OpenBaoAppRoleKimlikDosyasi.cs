using System.Text;

namespace TupBayiProje.Moduller.Tenancy.Altyapi;

// RoleID kalici file-secret'tan, wrapped SecretID ise tek kullanimlik inbox'tan okunur.
// Bu sinir OpenBao unwrap'i yapmaz; teslim materyali hazir degilse fail-closed kalir.
internal sealed class OpenBaoAppRoleKimlikDosyasi : IDisposable
{
    private const int AzamiKimlikBayti = 4096;
    private static readonly Encoding KatiAscii = Encoding.GetEncoding(
        Encoding.ASCII.CodePage,
        EncoderFallback.ExceptionFallback,
        DecoderFallback.ExceptionFallback);
    private readonly string _roleIdYolu;
    private readonly string _wrappedSecretIdYolu;
    private readonly Func<string, bool> _temizle;
    private int _wrappedTuketildi;

    private OpenBaoAppRoleKimlikDosyasi(string roleIdYolu, string wrappedSecretIdYolu, Func<string, bool> temizle)
    {
        YolDogrula(roleIdYolu, nameof(roleIdYolu));
        YolDogrula(wrappedSecretIdYolu, nameof(wrappedSecretIdYolu));
        if (string.Equals(Path.GetFullPath(roleIdYolu), Path.GetFullPath(wrappedSecretIdYolu), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("AppRole kimlik dosyalari ayni olamaz.");

        _roleIdYolu = Path.GetFullPath(roleIdYolu);
        _wrappedSecretIdYolu = Path.GetFullPath(wrappedSecretIdYolu);
        _temizle = temizle ?? throw new ArgumentNullException(nameof(temizle));
    }

    internal static OpenBaoAppRoleKimlikDosyasi TestIcinOlustur(
        string roleIdYolu,
        string wrappedSecretIdYolu,
        Func<string, bool>? temizle = null) =>
        new(roleIdYolu, wrappedSecretIdYolu, temizle ?? DosyayiSil);

    internal static void AtomikWrappedSecretIdYayinla(string hedefYolu, string wrappedSecretId)
    {
        YolDogrula(hedefYolu, nameof(hedefYolu));
        OpenBaoAppRoleGiris.MetinDogrula(wrappedSecretId, nameof(wrappedSecretId));
        var hedef = Path.GetFullPath(hedefYolu);
        var gecici = Path.Combine(Path.GetDirectoryName(hedef)!, $".{Path.GetFileName(hedef)}.{Guid.NewGuid():N}");
        try
        {
            using (var dosya = new FileStream(gecici, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (OperatingSystem.IsLinux())
                    File.SetUnixFileMode(gecici, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                var baytlar = KatiAscii.GetBytes(wrappedSecretId);
                dosya.Write(baytlar);
                dosya.Flush(flushToDisk: true);
            }
            File.Move(gecici, hedef, overwrite: false);
        }
        finally
        {
            if (File.Exists(gecici))
                File.Delete(gecici);
        }
    }

    internal Task<string> RoleIdOkuAsync(CancellationToken cancellationToken = default) =>
        OkuAsync(_roleIdYolu, cancellationToken);

    internal async Task<string> WrappedSecretIdTuketAsync(CancellationToken cancellationToken = default)
    {
        if (Interlocked.Exchange(ref _wrappedTuketildi, 1) != 0)
            throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.Tekrar);

        string deger;
        try
        {
            deger = await OkuAsync(_wrappedSecretIdYolu, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Dosya mevcut kalirsa crash/iptal sonrasi replay'e acik kapı birakilmaz.
            _ = _temizle(_wrappedSecretIdYolu);
            throw;
        }

        if (!_temizle(_wrappedSecretIdYolu))
            throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.Temizlenemedi);
        return deger;
    }

    public void Dispose() { }

    private static async Task<string> OkuAsync(string yol, CancellationToken cancellationToken)
    {
        try
        {
            var bilgi = new FileInfo(yol);
            if (!bilgi.Exists || (bilgi.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0
                || bilgi.LinkTarget is not null || bilgi.Length is <= 0 or > AzamiKimlikBayti)
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);

            if (OperatingSystem.IsLinux())
            {
                var mod = File.GetUnixFileMode(yol);
                if ((mod & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                    | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0
                    || (mod & UnixFileMode.UserRead) == 0)
                    throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);
            }

            await using var akim = new FileStream(yol, new FileStreamOptions
            {
                Access = FileAccess.Read,
                Mode = FileMode.Open,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = 256,
            });
            var baytlar = new byte[AzamiKimlikBayti + 1];
            var toplam = 0;
            while (toplam < baytlar.Length)
            {
                var okunan = await akim.ReadAsync(baytlar.AsMemory(toplam), cancellationToken).ConfigureAwait(false);
                if (okunan == 0) break;
                toplam += okunan;
            }
            if (toplam == 0 || toplam > AzamiKimlikBayti)
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);

            var deger = KatiAscii.GetString(baytlar, 0, toplam);
            if (deger.Any(k => k < '!' || k > '~'))
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);
            return deger;
        }
        catch (OpenBaoKimlikDosyasiHatasi)
        {
            throw;
        }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
        {
            throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);
        }
    }

    private static bool DosyayiSil(string yol)
    {
        try
        {
            if (!File.Exists(yol)) return true;
            File.Delete(yol);
            return !File.Exists(yol);
        }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException) { return false; }
    }

    private static void YolDogrula(string yol, string ad)
    {
        if (string.IsNullOrWhiteSpace(yol) || !Path.IsPathFullyQualified(yol))
            throw new ArgumentException("Credential dosya yolu mutlak olmalidir.", ad);
    }
}

internal enum OpenBaoKimlikDosyasiHataSinifi { GecersizDosya, Temizlenemedi, Tekrar }

internal sealed class OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi sinif)
    : InvalidOperationException($"OpenBao AppRole kimlik teslimi basarisiz: {sinif}.")
{
    internal OpenBaoKimlikDosyasiHataSinifi Sinif { get; } = sinif;
}
