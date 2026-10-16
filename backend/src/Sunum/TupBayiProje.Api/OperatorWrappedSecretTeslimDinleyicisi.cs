using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using TupBayiProje.Moduller.Tenancy.Altyapi;

#pragma warning disable CA1848, CA2101 // Bu kanal yalniz Linux container icinde sabit ASCII path kullanir.

namespace TupBayiProje.Api;

// Operatorden gelen wrapped SecretID'yi yalniz bir kez, API'nin sahip oldugu tmpfs inbox'a alir.
// Bu kanal bir endpoint degildir; socket ACL'si ve SO_PEERCRED birlikte uygulanir.
internal sealed class OperatorWrappedSecretTeslimDinleyicisi : BackgroundService
{
    private const int AzamiCerceve = 4096;
    private const uint OperatorUid = 2000;
    private const uint OperatorGid = 2000;
    private readonly string _socketYolu;
    private readonly string _wrappedYolu;
    private readonly ILogger<OperatorWrappedSecretTeslimDinleyicisi> _log;

    internal OperatorWrappedSecretTeslimDinleyicisi(IConfiguration yapilandirma, ILogger<OperatorWrappedSecretTeslimDinleyicisi> log)
    {
        _socketYolu = Gerekli(yapilandirma["TenantSecret:DeliverySocketPath"], "DeliverySocketPath");
        _wrappedYolu = Gerekli(yapilandirma["TenantSecret:WrappedIdPath"], "WrappedIdPath");
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!OperatingSystem.IsLinux() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
            throw new PlatformNotSupportedException("Operator teslimi yalniz linux-x64 container icin dogrulandi.");
        var dizin = Path.GetDirectoryName(_socketYolu) ?? throw new InvalidOperationException("Teslim socket dizini gecersiz.");
        if (_socketYolu != "/run/tbp-teslim/teslim.sock" || _wrappedYolu != "/run/tbp-private/inbox/wrapped-secret-id")
            throw new InvalidOperationException("Operator teslim yollari sabit pilot sinirinin disinda.");
        Directory.CreateDirectory("/run/tbp-private/inbox", UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        if (!Directory.Exists(dizin)) throw new InvalidOperationException("Teslim socket dizini yok.");
        StaleSocketTemizle();

        using var dinleyici = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        dinleyici.Bind(new UnixDomainSocketEndPoint(_socketYolu));
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(_socketYolu, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupWrite);
        dinleyici.Listen(1);
        _log.LogInformation("Operator teslim kanali hazir.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                using var baglanti = await dinleyici.AcceptAsync(stoppingToken);
                var kabul = await KabulEtAsync(baglanti, stoppingToken);
                await AckAsync(baglanti, kabul, stoppingToken);
                if (kabul)
                    break;
            }
        }
        finally
        {
            try { File.Delete(_socketYolu); } catch (IOException) { }
        }
    }

    private async Task<bool> KabulEtAsync(Socket baglanti, CancellationToken ct)
    {
        if (!OperatorKimligiMi(baglanti)) return false;
        using var butce = CancellationTokenSource.CreateLinkedTokenSource(ct);
        butce.CancelAfter(TimeSpan.FromSeconds(5));
        var baslik = new byte[4];
        var govde = new byte[AzamiCerceve];
        try
        {
            if (!await TamOkuAsync(baglanti, baslik, butce.Token)) return false;
            var uzunluk = BinaryPrimitives.ReadUInt32BigEndian(baslik);
            if (uzunluk is < 1 or > AzamiCerceve) return false;
            if (!await TamOkuAsync(baglanti, govde.AsMemory(0, (int)uzunluk), butce.Token)) return false;
            if (await baglanti.ReceiveAsync(new byte[1], SocketFlags.None, butce.Token) != 0) return false;
            if (!AsciiCerceveMi(govde.AsSpan(0, (int)uzunluk))) return false;

            var wrapped = System.Text.Encoding.ASCII.GetString(govde, 0, (int)uzunluk);
            OpenBaoWrappedSecretIdTeslimi.AtomikYayinla(_wrappedYolu, wrapped);
            return true;
        }
        catch (Exception hata) when (hata is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            _log.LogWarning("Operator teslimi reddedildi: {Sinif}", hata.GetType().Name);
            return false;
        }
        finally { CryptographicOperations.ZeroMemory(govde); }
    }

    private static async Task<bool> TamOkuAsync(Socket socket, Memory<byte> hedef, CancellationToken ct)
    {
        var toplam = 0;
        while (toplam < hedef.Length)
        {
            var okunan = await socket.ReceiveAsync(hedef[toplam..], SocketFlags.None, ct);
            if (okunan == 0) return false;
            toplam += okunan;
        }
        return true;
    }

    private static bool AsciiCerceveMi(ReadOnlySpan<byte> veri)
    {
        if (veri.Length == 0) return false;
        foreach (var b in veri)
            if (b is < (byte)'!' or > (byte)'~') return false;
        return true;
    }

    private static async Task AckAsync(Socket socket, bool kabul, CancellationToken ct) =>
        await socket.SendAsync(new[] { kabul ? (byte)'K' : (byte)'R' }, SocketFlags.None, ct);

    private static string Gerekli(string? deger, string ad) =>
        !string.IsNullOrWhiteSpace(deger) && Path.IsPathFullyQualified(deger)
            ? deger
            : throw new InvalidOperationException($"Tenant secret {ad} ayari mutlak olmalidir.");

    private static bool OperatorKimligiMi(Socket socket)
    {
        if (!OperatingSystem.IsLinux()) return false;
        var kimlik = new byte[12];
        var uzunluk = kimlik.Length;
        var sonuc = getsockopt(socket.Handle, SolSocket, SoPeerCred, kimlik, ref uzunluk);
        return sonuc == 0 && uzunluk == kimlik.Length
            && BinaryPrimitives.ReadUInt32LittleEndian(kimlik.AsSpan(4)) == OperatorUid
            && BinaryPrimitives.ReadUInt32LittleEndian(kimlik.AsSpan(8)) == OperatorGid;
    }

    private void StaleSocketTemizle()
    {
        if (lstat(_socketYolu, out var durum) != 0)
            return;
        if ((durum.Mode & 0xF000) != 0xC000 || durum.Uid != 1654 || durum.LinkCount != 1)
            throw new InvalidOperationException("Teslim socket yolu beklenmeyen tip veya sahipte.");
        if (unlink(_socketYolu) != 0)
            throw new InvalidOperationException("Stale teslim socket'i kaldirilamadi.");
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnixStat
    {
        internal ulong Device, Inode, LinkCount;
        internal uint Mode, Uid, Gid;
        private int Pad;
        private ulong Rdev;
        private long Size, BlockSize, Blocks;
        private long Atime, AtimeNsec, Mtime, MtimeNsec, Ctime, CtimeNsec;
        private long Reserved0, Reserved1, Reserved2;
    }

    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern int lstat([MarshalAs(UnmanagedType.LPStr)] string path, out UnixStat stat);

    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern int unlink([MarshalAs(UnmanagedType.LPStr)] string path);

    private const int SolSocket = 1;
    private const int SoPeerCred = 17;

    [DllImport("libc", SetLastError = true)]
    private static extern int getsockopt(nint socket, int level, int option, byte[] value, ref int length);
}
#pragma warning restore CA1848, CA2101
