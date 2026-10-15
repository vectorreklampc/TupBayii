using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace TupBayiProje.EntegrasyonTests;

// TBP-60 TEST-ONLY PoC yardimcisi: production approval degildir; urun teslim kanali veya onayli tasarim degildir.
// Linux libc cagrilari yalniz DockerWrappedSecretTeslimTests ic modunda (Linux container icinde) kullanilir.
[SupportedOSPlatform("linux")]
internal static class TeslimLinuxNative
{
#pragma warning disable CA2101 // libc yollari dar ASCII olarak marshal edilir; yollar sabit ve ASCII'dir.
    internal const uint TipMaskesi = 0xF000;
    internal const uint TipDizin = 0x4000;
    internal const uint TipNormalDosya = 0x8000;
    internal const uint TipSoket = 0xC000;
    private const int Enoent = 2;
    private const int AtFdcwd = -100;
    private const int ODirectory = 0x10000;
    private const int ONoFollow = 0x20000;
    private const int OCloExec = 0x80000;
    private const int AtSymlinkNoFollow = 0x100;
    private const uint RenameNoReplace = 1;

    // x86_64 glibc struct stat: 144 bayt. Ayrilmis alan 3 x long'dur; kisa struct kernel yazimiyla stack tasirir.
    [StructLayout(LayoutKind.Sequential)]
    private struct Stat
    {
        internal ulong Device, Inode, LinkCount;
        internal uint Mode, Uid, Gid;
        private int Pad;
        private ulong Rdev;
        internal long Size;
        private long BlockSize, Blocks;
        private long Atime, AtimeNsec, Mtime, MtimeNsec, Ctime, CtimeNsec;
        private long Reserved0, Reserved1, Reserved2;
    }

    internal readonly record struct Durum(uint Tip, uint Izin, uint Uid, uint Gid, ulong LinkSayisi, long Boyut);

    internal static void MimariDogrula()
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64 || Marshal.SizeOf<Stat>() != 144)
            throw new PlatformNotSupportedException("TBP60 teslim PoC yalniz linux-x64 stat duzeniyle calisir.");
    }

    // Symlink izlenmez; yol yoksa null. Diger hatalar fail-closed.
    internal static Durum? LDurum(string yol)
    {
        if (lstat(yol, out var s) != 0)
        {
            var hata = Marshal.GetLastPInvokeError();
            if (hata == Enoent) return null;
            throw new IOException($"lstat basarisiz (errno {hata}).");
        }
        return new(s.Mode & TipMaskesi, s.Mode & 0xFFF, s.Uid, s.Gid, s.LinkCount, s.Size);
    }

    internal static void IzinAyarla(string yol, uint izin)
    {
        if (chmod(yol, izin) != 0)
            throw new IOException($"chmod basarisiz (errno {Marshal.GetLastPInvokeError()}).");
    }

    internal static void Kaldir(string yol)
    {
        if (unlink(yol) != 0)
            throw new IOException($"unlink basarisiz (errno {Marshal.GetLastPInvokeError()}).");
    }

    // Parent dizini descriptor'a baglar; child'i symlink takip etmeden ayni dizin descriptor'i ile siler.
    // fstatat/unlinkat atomik bir inode silme islemi degildir. Fixture'da operator ro mount, dizin
    // API UID'si tek yazandir; sticky bit ek savunmadir, bu modda esas sinir yazma iznidir.
    // Ayni UID'nin kotu niyetli koduna karsi garanti verilmez.
    internal static bool SocketKaldirGuvende(
        string dizin,
        string ad,
        uint beklenenUid,
        Action? beforeUnlink = null)
    {
        if (string.IsNullOrEmpty(ad) || ad is "." or ".." || ad.Contains('/'))
            throw new ArgumentException("Socket adi yalniz tek path parcasi olmali.", nameof(ad));

        var dirfd = open(dizin, ODirectory | ONoFollow | OCloExec);
        if (dirfd < 0)
            throw new IOException($"socket dizini acilamadi (errno {Marshal.GetLastPInvokeError()}).");

        try
        {
            if (fstatat(dirfd, ad, out var durum, AtSymlinkNoFollow) != 0)
            {
                var hata = Marshal.GetLastPInvokeError();
                if (hata == Enoent) return false;
                throw new IOException($"fstatat basarisiz (errno {hata}).");
            }

            if ((durum.Mode & TipMaskesi) != TipSoket || durum.Uid != beklenenUid)
                throw new InvalidOperationException("Socket yolu beklenmeyen tip veya sahipte; fail-closed.");

            beforeUnlink?.Invoke();
            if (fstatat(dirfd, ad, out var sonDurum, AtSymlinkNoFollow) != 0)
                throw new InvalidOperationException("Socket yolu cleanup sirasinda degisti; fail-closed.");
            if (sonDurum.Device != durum.Device || sonDurum.Inode != durum.Inode)
                throw new InvalidOperationException("Socket yolu cleanup sirasinda degisti; fail-closed.");

            if (unlinkat(dirfd, ad, 0) != 0)
            {
                var hata = Marshal.GetLastPInvokeError();
                if (hata == Enoent) return false;
                throw new IOException($"unlinkat basarisiz (errno {hata}).");
            }

            return true;
        }
        finally
        {
            _ = close(dirfd);
        }
    }

    // Ayni dizinde atomik ve uzerine yazmayan tasima: hedef varsa EEXIST ile reddedilir.
    internal static void UzerineYazmadanTasi(string kaynak, string hedef)
    {
        if (renameat2(AtFdcwd, kaynak, AtFdcwd, hedef, RenameNoReplace) != 0)
            throw new IOException($"renameat2 basarisiz (errno {Marshal.GetLastPInvokeError()}).");
    }

    internal static uint UmaskAyarla(uint maske) => umask(maske);
    internal static uint EtkiliUid() => geteuid();
    internal static uint EtkiliGid() => getegid();
    internal static uint GercekUid() => getuid();
    internal static uint GercekGid() => getgid();

    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int lstat([MarshalAs(UnmanagedType.LPStr)] string path, out Stat stat);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int open([MarshalAs(UnmanagedType.LPStr)] string path, int flags);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int fstatat(int dirfd, [MarshalAs(UnmanagedType.LPStr)] string path, out Stat stat, int flags);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int chmod([MarshalAs(UnmanagedType.LPStr)] string path, uint mode);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int unlink([MarshalAs(UnmanagedType.LPStr)] string path);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)] private static extern int unlinkat(int dirfd, [MarshalAs(UnmanagedType.LPStr)] string path, int flags);
    [DllImport("libc", SetLastError = true)] private static extern int close(int fd);
    [DllImport("libc", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern int renameat2(int olddirfd, [MarshalAs(UnmanagedType.LPStr)] string oldpath, int newdirfd, [MarshalAs(UnmanagedType.LPStr)] string newpath, uint flags);
    [DllImport("libc")] private static extern uint umask(uint mask);
    [DllImport("libc")] private static extern uint geteuid();
    [DllImport("libc")] private static extern uint getegid();
    [DllImport("libc")] private static extern uint getuid();
    [DllImport("libc")] private static extern uint getgid();
#pragma warning restore CA2101
}

// Operator container'inda .NET 10 file-based app olarak calisan kaynak (resource mapping ile kopyalanir).
// TEST-ONLY PoC: production approval degildir. Sentetik wrapped token yalniz operator proses belleginde
// RandomNumberGenerator ile uretilir; env/arg/stdin/dosya/log'a konmaz. Stdout'a yalniz sabit sonuc kodu yazilir.
internal static class TeslimOperatorKaynagi
{
    internal const string Metin = """
        #:property PublishAot=false
        #:property Nullable=enable
        #:property ImplicitUsings=enable
        // TBP-60 TEST-ONLY PoC operatoru; production approval degildir.
        using System.Buffers.Binary;
        using System.Net.Sockets;
        using System.Security.Cryptography;
        using System.Text;

        const string PaylasilanDizin = "/run/tbp-teslim";
        const string SoketYolu = "/run/tbp-teslim/teslim.sock";
        const byte Kabul = 0x4B;
        const byte Ret = 0x52;
        const string Alfabe = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";

        var mod = args.Length == 1 ? args[0] : string.Empty;
        var basarili = mod switch
        {
            "yabanci" => Yabanci(),
            "peer" => await PeerAsync(),
            "hepsi" => await HepsiAsync(),
            "ikinci" => Ikinci(),
            _ => Yaz("mod", "GECERSIZ", false),
        };
        return basarili ? 0 : 3;

        static bool Yaz(string adim, string kod, bool beklenen)
        {
            Console.Out.WriteLine("TBP60_OPERATOR " + adim + "=" + kod);
            Console.Out.Flush();
            return beklenen;
        }

        static string Durum(string[] satirlar, string anahtar)
        {
            foreach (var satir in satirlar)
                if (satir.StartsWith(anahtar + ":", StringComparison.Ordinal))
                    return satir[(anahtar.Length + 1)..].Trim();
            return string.Empty;
        }

        static bool KimlikDogru(string uid, string gid)
        {
            var satirlar = File.ReadAllLines("/proc/self/status");
            var uidler = Durum(satirlar, "Uid").Split('\t', StringSplitOptions.RemoveEmptyEntries);
            var gidler = Durum(satirlar, "Gid").Split('\t', StringSplitOptions.RemoveEmptyEntries);
            var dogru = uidler.Length == 4 && Array.TrueForAll(uidler, u => u == uid)
                && gidler.Length == 4 && Array.TrueForAll(gidler, g => g == gid)
                && Durum(satirlar, "CapEff") == "0000000000000000"
                && Durum(satirlar, "CapPrm") == "0000000000000000"
                && Durum(satirlar, "CapBnd") == "0000000000000000"
                && Durum(satirlar, "NoNewPrivs") == "1";
            return Yaz("kimlik", dogru ? "DOGRU" : "YANLIS", dogru);
        }

        static bool EkGrupVar(string gid)
        {
            var gruplar = Durum(File.ReadAllLines("/proc/self/status"), "Groups").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return Array.IndexOf(gruplar, gid) >= 0;
        }

        static Socket Baglan()
        {
            var soket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            try
            {
                soket.Connect(new UnixDomainSocketEndPoint(SoketYolu));
                return soket;
            }
            catch
            {
                soket.Dispose();
                throw;
            }
        }

        static async Task<int> AckOkuAsync(Socket soket)
        {
            var ack = new byte[1];
            using var sure = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            try
            {
                var okunan = await soket.ReceiveAsync(ack, SocketFlags.None, sure.Token);
                return okunan == 1 ? ack[0] : -1;
            }
            catch (Exception hata) when (hata is SocketException or OperationCanceledException)
            {
                return -1;
            }
        }

        static string AckKodu(int ack) => ack == Kabul ? "KABUL" : ack == Ret ? "RET" : "KAPANDI";

        static async Task GonderAsync(Socket soket, byte[] veri)
        {
            var gonderilen = 0;
            while (gonderilen < veri.Length)
                gonderilen += await soket.SendAsync(veri.AsMemory(gonderilen), SocketFlags.None);
        }

        static bool Yabanci()
        {
            if (!KimlikDogru("3000", "3000")) return false;
            try
            {
                using var soket = Baglan();
                return Yaz("yabanci", "BAGLANDI", false);
            }
            catch (SocketException hata) when (hata.SocketErrorCode == SocketError.AccessDenied)
            {
                return Yaz("yabanci", "EACCES", true);
            }
            catch (SocketException)
            {
                return Yaz("yabanci", "BEKLENMEYEN", false);
            }
        }

        static async Task<bool> PeerAsync()
        {
            if (!KimlikDogru("2000", "0")) return false;
            if (!EkGrupVar("2000")) return Yaz("ek_grup", "YOK", false);
            try
            {
                // Dosya sistemi izni ek grup 2000 ile gecer; SO_PEERCRED birincil gid 0'i gosterir.
                using var soket = Baglan();
                var ack = await AckOkuAsync(soket);
                return Yaz("peer", AckKodu(ack), ack == Ret);
            }
            catch (SocketException)
            {
                return Yaz("peer", "BAGLANAMADI", false);
            }
        }

        static bool Ikinci()
        {
            if (!KimlikDogru("2000", "2000")) return false;
            try
            {
                using var soket = Baglan();
                return Yaz("ikinci", "ACIK", false);
            }
            catch (SocketException)
            {
                return Yaz("ikinci", "KAPALI", true);
            }
        }

        static bool SaltOkunurBagli()
        {
            foreach (var satir in File.ReadAllLines("/proc/self/mountinfo"))
            {
                var alanlar = satir.Split(' ');
                if (alanlar.Length > 5 && alanlar[4] == PaylasilanDizin)
                    return Array.IndexOf(alanlar[5].Split(','), "ro") >= 0;
            }
            return false;
        }

        static bool DokunmaDenemesi()
        {
            var yol = Path.Combine(PaylasilanDizin, "operator-yazma-denemesi");
            try
            {
                using (File.Open(yol, FileMode.CreateNew, FileAccess.Write)) { }
                try { File.Delete(yol); } catch (IOException) { }
                return Yaz("touch", "YAZILDI", false);
            }
            catch (Exception hata) when (hata is IOException or UnauthorizedAccessException)
            {
                return Yaz("touch", "RET", true);
            }
        }

        static bool SilmeDenemesi()
        {
            var reddedildi = false;
            try
            {
                File.Delete(SoketYolu);
            }
            catch (Exception hata) when (hata is IOException or UnauthorizedAccessException)
            {
                reddedildi = true;
            }
            var hala = Path.Exists(SoketYolu);
            return Yaz("rm", reddedildi && hala ? "RET" : "SILINDI", reddedildi && hala);
        }

        static byte[] Cerceve(uint baslikUzunlugu, byte[] govde)
        {
            var cerceve = new byte[4 + govde.Length];
            BinaryPrimitives.WriteUInt32BigEndian(cerceve, baslikUzunlugu);
            govde.CopyTo(cerceve, 4);
            return cerceve;
        }

        static byte[] Dolgu(int uzunluk)
        {
            var dolgu = new byte[uzunluk];
            Array.Fill(dolgu, (byte)'a');
            return dolgu;
        }

        static async Task<bool> NegatifAsync(string ad, byte[] cerceve)
        {
            try
            {
                using var soket = Baglan();
                try
                {
                    await GonderAsync(soket, cerceve);
                    soket.Shutdown(SocketShutdown.Send);
                }
                catch (SocketException) { }
                var ack = await AckOkuAsync(soket);
                return Yaz(ad, AckKodu(ack), ack == Ret);
            }
            catch (SocketException)
            {
                return Yaz(ad, "BAGLANAMADI", false);
            }
        }

        static async Task<bool> YavasAsync()
        {
            try
            {
                using var soket = Baglan();
                await GonderAsync(soket, Cerceve(16, []));
                // API 5 sn cerceve suresini asan baglantiyi reddetmelidir; govde hic gonderilmez.
                await Task.Delay(TimeSpan.FromSeconds(7));
                var ack = await AckOkuAsync(soket);
                return Yaz("yavas", AckKodu(ack), ack == Ret);
            }
            catch (SocketException)
            {
                return Yaz("yavas", "BAGLANAMADI", false);
            }
        }

        static async Task<bool> GecerliAsync()
        {
            var onEk = Encoding.ASCII.GetBytes("tbp60-wrap-" + "sentinel.");
            const int RastgeleUzunluk = 48;
            var uzunluk = onEk.Length + RastgeleUzunluk;
            var cerceve = GC.AllocateArray<byte>(4 + uzunluk, pinned: true);
            var rastgele = GC.AllocateArray<byte>(RastgeleUzunluk, pinned: true);
            try
            {
                BinaryPrimitives.WriteUInt32BigEndian(cerceve, (uint)uzunluk);
                onEk.CopyTo(cerceve, 4);
                RandomNumberGenerator.Fill(rastgele);
                for (var i = 0; i < RastgeleUzunluk; i++)
                    cerceve[4 + onEk.Length + i] = (byte)Alfabe[rastgele[i] & 63];
                using var soket = Baglan();
                await GonderAsync(soket, cerceve);
                soket.Shutdown(SocketShutdown.Send);
                var ack = await AckOkuAsync(soket);
                return Yaz("gecerli", AckKodu(ack), ack == Kabul);
            }
            catch (SocketException)
            {
                return Yaz("gecerli", "BAGLANAMADI", false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(cerceve);
                CryptographicOperations.ZeroMemory(rastgele);
            }
        }

        static async Task<bool> HepsiAsync()
        {
            if (!KimlikDogru("2000", "2000")) return false;
            var tamam = Yaz("ro_mount", SaltOkunurBagli() ? "EVET" : "HAYIR", SaltOkunurBagli());
            tamam &= DokunmaDenemesi();
            tamam &= SilmeDenemesi();
            tamam &= await NegatifAsync("eksik", Cerceve(32, Dolgu(10)));
            tamam &= await NegatifAsync("fazla", Cerceve(16, Dolgu(17)));
            tamam &= await YavasAsync();
            tamam &= await NegatifAsync("uzunluk_sifir", Cerceve(0, []));
            tamam &= await NegatifAsync("uzunluk_asiri", Cerceve(4097, []));
            tamam &= await NegatifAsync("gecersiz_karakter", Cerceve(8, Encoding.ASCII.GetBytes("abcd/efg")));
            tamam &= await GecerliAsync();
            return tamam;
        }
        """;
}
