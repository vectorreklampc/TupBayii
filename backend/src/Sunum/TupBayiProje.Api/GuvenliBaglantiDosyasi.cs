using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TupBayiProje.Api;

internal static class GuvenliBaglantiDosyasi
{
    private const int OReadOnly = 0;
    private const int ONoFollow = 0x20000;
    private const int OCloseOnExec = 0x80000;

    internal static string Oku(string yol)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64
            || !Path.IsPathFullyQualified(yol))
            throw new InvalidOperationException("Baglanti dosyasi yalniz linux-x64 mutlak yoldan okunur.");

        using var handle = new SafeFileHandle(open(yol, OReadOnly | ONoFollow | OCloseOnExec), ownsHandle: true);
        if (handle.IsInvalid || fstat(handle, out var durum) != 0
            || (durum.Mode & 0xF000) != 0x8000 || (durum.Mode & 0x1FF) != 0x180
            || durum.Uid != geteuid() || durum.LinkCount != 1 || durum.Size is <= 0 or > 4096)
            throw new InvalidOperationException("Baglanti dosyasi guvenli degil.");

        using var akis = new FileStream(handle, FileAccess.Read);
        var baytlar = new byte[4097];
        var uzunluk = 0;
        while (uzunluk < baytlar.Length)
        {
            var okunan = akis.Read(baytlar, uzunluk, baytlar.Length - uzunluk);
            if (okunan == 0) break;
            uzunluk += okunan;
        }
        if (uzunluk is <= 0 or > 4096)
            throw new InvalidOperationException("Baglanti dosyasi boyutu gecersiz.");
        var deger = System.Text.Encoding.UTF8.GetString(baytlar, 0, uzunluk).TrimEnd('\r', '\n');
        if (string.IsNullOrWhiteSpace(deger) || deger.Contains('\0'))
            throw new InvalidOperationException("Baglanti dosyasi icerigi gecersiz.");
        return deger;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnixStat
    {
        internal ulong Device, Inode, LinkCount;
        internal uint Mode, Uid, Gid;
        private int Pad;
        private ulong Rdev;
        internal long Size, BlockSize, Blocks;
        private long Atime, AtimeNsec, Mtime, MtimeNsec, Ctime, CtimeNsec;
        private long Reserved0, Reserved1, Reserved2;
    }

#pragma warning disable CA2101 // Linux container mutlak dosya yolu UTF-8 narrow path olarak aktarilir.
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern nint open([MarshalAs(UnmanagedType.LPStr)] string path, int flags);
#pragma warning restore CA2101
    [DllImport("libc", SetLastError = true)] private static extern int fstat(SafeFileHandle handle, out UnixStat stat);
    [DllImport("libc")] private static extern uint geteuid();
}
