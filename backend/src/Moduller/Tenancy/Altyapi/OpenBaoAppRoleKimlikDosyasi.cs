using System.Text;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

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

    internal static OpenBaoAppRoleKimlikDosyasi Olustur(
        string roleIdYolu,
        string wrappedSecretIdYolu) =>
        new(roleIdYolu, wrappedSecretIdYolu, DosyayiSil);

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
        if (OperatingSystem.IsLinux())
            return await OkuLinuxAsync(yol, cancellationToken).ConfigureAwait(false);

        return await OkuPathBasedAsync(yol, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string> OkuLinuxAsync(string yol, CancellationToken cancellationToken)
    {
        UnixCredentialNative.SafeCredentialHandle? dosya = null;
        try
        {
            dosya = UnixCredentialNative.AcikGecerliDosya(yol);
            var durum = UnixCredentialNative.DurumAl(dosya);
            if (!durum.NormalDosya || durum.LinkSayisi != 1 || durum.SahipUid != UnixCredentialNative.EtkiliUid())
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);

            if ((durum.Mode & 0x1FF) != 0x180) // owner read/write, no group/other bits
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);

            var fileHandle = new SafeFileHandle(dosya.Devret(), ownsHandle: true);
            dosya = null;
            await using var akim = new FileStream(fileHandle, FileAccess.Read, 256, isAsync: false);
            if (durum.Boyut is <= 0 or > AzamiKimlikBayti)
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);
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
        finally
        {
            dosya?.Dispose();
        }
    }

    private static async Task<string> OkuPathBasedAsync(string yol, CancellationToken cancellationToken)
    {
        try
        {
            var bilgi = new FileInfo(yol);
            if (!bilgi.Exists || (bilgi.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0
                || bilgi.LinkTarget is not null || bilgi.Length is <= 0 or > AzamiKimlikBayti)
                throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya);

            var akim = new FileStream(yol, new FileStreamOptions
            {
                Access = FileAccess.Read,
                Mode = FileMode.Open,
                Share = FileShare.None,
                Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
                BufferSize = 256,
            });
            await using (akim.ConfigureAwait(false))
            {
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
        }
        catch (OpenBaoKimlikDosyasiHatasi) { throw; }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException or ArgumentException or DecoderFallbackException)
        { throw new OpenBaoKimlikDosyasiHatasi(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya); }
    }

    private static bool DosyayiSil(string yol)
    {
        if (OperatingSystem.IsLinux())
            return UnixCredentialNative.KimlikAyniysaSil(yol);
        try
        {
            if (!File.Exists(yol)) return true;
            File.Delete(yol);
            return !File.Exists(yol);
        }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException) { return false; }
    }

    private static class UnixCredentialNative
    {
#pragma warning disable CA2101 // libc paths are explicitly marshalled as narrow UTF-8-compatible bytes.
        private const int O_RDONLY = 0;
        private const int O_NOFOLLOW = 0x20000;
        private const int O_CLOEXEC = 0x80000;
        private const uint S_IFMT = 0xF000;
        private const uint S_IFREG = 0x8000;

        internal sealed class SafeCredentialHandle : SafeHandleZeroOrMinusOneIsInvalid
        {
            internal SafeCredentialHandle(nint value) : base(ownsHandle: true) => SetHandle(value);
            internal bool IsInvalidHandle => IsInvalid;
            internal nint Devret()
            {
                var value = DangerousGetHandle();
                SetHandleAsInvalid();
                return value;
            }
            protected override bool ReleaseHandle() => close(DangerousGetHandle()) == 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Stat
        {
            internal ulong Device, Inode, LinkCount;
            internal uint Mode, Uid, Gid;
            private int Pad;
            private ulong Rdev;
            internal ulong Size;
            private ulong BlockSize, Blocks;
            private long Atime, AtimeNsec, Mtime, MtimeNsec, Ctime, CtimeNsec;
            private int Reserved0, Reserved1, Reserved2;
        }

        internal readonly record struct Durum(ulong Device, ulong Inode, ulong LinkSayisi, uint Mode, uint SahipUid, long Boyut)
        {
            internal bool NormalDosya => (Mode & S_IFMT) == S_IFREG;
        }

        internal static SafeCredentialHandle AcikGecerliDosya(string yol)
        {
            var handle = open(yol, O_RDONLY | O_NOFOLLOW | O_CLOEXEC, 0);
            var sonuc = new SafeCredentialHandle(handle);
            if (sonuc.IsInvalidHandle)
            {
                sonuc.Dispose();
                throw new IOException("Credential dosyasi guvenli descriptor ile acilamadi.");
            }
            return sonuc;
        }

        internal static Durum DurumAl(SafeCredentialHandle handle)
        {
            if (fstat(handle.DangerousGetHandle(), out var durum) != 0)
                throw new IOException("Credential descriptor durumu okunamadi.");
            return new(durum.Device, durum.Inode, durum.LinkCount, durum.Mode, durum.Uid, checked((long)durum.Size));
        }

        internal static uint EtkiliUid() => geteuid();

        internal static bool KimlikAyniysaSil(string yol)
        {
            try
            {
                using var dosya = AcikGecerliDosya(yol);
                var descriptorDurumu = DurumAl(dosya);
                if (!descriptorDurumu.NormalDosya || descriptorDurumu.LinkSayisi != 1 || descriptorDurumu.SahipUid != EtkiliUid())
                    return false;
                if (lstat(yol, out var yolDurumu) != 0 || yolDurumu.Inode != descriptorDurumu.Inode)
                    return false;
                // unlink basarisi, descriptor ile ayni inode icin path adinin kaldirildigini kesinler.
                return unlink(yol) == 0;
            }
            catch (Exception hata) when (hata is IOException or UnauthorizedAccessException) { return false; }
        }

        [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern nint open([MarshalAs(UnmanagedType.LPStr)] string path, int flags, int mode);
        [DllImport("libc", SetLastError = true)] private static extern int close(nint fd);
        [DllImport("libc", SetLastError = true)] private static extern int fstat(nint fd, out Stat stat);
        [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int lstat([MarshalAs(UnmanagedType.LPStr)] string path, out Stat stat);
        [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int unlink([MarshalAs(UnmanagedType.LPStr)] string path);
        [DllImport("libc")] private static extern uint geteuid();
#pragma warning restore CA2101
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
