using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using Docker.DotNet;
using Docker.DotNet.Models;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Volumes;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// TBP-60 TEST-ONLY PoC: Docker credential teslim oracle'i. Production approval, onayli urun teslim kanali veya
// TBP-60 kabul karari DEGILDIR. Dis mod (host) gercek Docker Desktop container'larini Testcontainers ile kurar; ic mod
// ayni test assembly'sini SDK container'inda API rolu olarak calistirir. Ic rol ortam bayragi dis orkestrasyonun
// container icinde tekrar baslamasini engeller. Docker yoksa test atlanmaz, hata verir.
//
// Topoloji: named volume yalniz Unix socket yolu icindir (init secret yokken 1654:2000 03710 sticky+setgid yapar). API 1654:1654,
// volume rw ve ozel /run/tbp-private gercek tmpfs (uid/gid 1654, 0700, noexec/nosuid/nodev). Operator 2000:2000,
// volume ro. Wrapped token operator belleginde uretilir; host degeri hic bilmez, yalniz sabit sentinel onekini tarar.
public sealed class DockerWrappedSecretTeslimTests
{
    private const string IcRolDegiskeni = "TBP60_DOCKER_TESLIM_IC_ROL";
    private const string RolApiCrash = "api-crash";
    private const string RolApiTeslim = "api-teslim";
    private const string SdkImaji = "mcr.microsoft.com/dotnet/sdk:10.0.302";

    private const string PaylasilanDizin = "/run/tbp-teslim";
    private const string SoketYolu = "/run/tbp-teslim/teslim.sock";
    private const string OzelDizin = "/run/tbp-private";
    private const string GelenKutusu = "/run/tbp-private/inbox";
    private const string WrappedYolu = "/run/tbp-private/inbox/wrapped-secret-id";
    private const string RoleIdYolu = "/run/tbp-private/role-id";
    private const string CrashSentineli = "/run/tbp-private/crash-sentinel";
    private const string BitirSinyali = "/tmp/tbp60-bitir";
    private const string OperatorKaynakYolu = "/opt/tbp-operator/operator.cs";

    private const string IsaretCrashHazir = "TBP60_TESLIM_CRASH_HAZIR";
    private const string IsaretSoketHazir = "TBP60_TESLIM_SOKET_HAZIR";
    private const string IsaretTuketildi = "TBP60_TESLIM_TUKETILDI";

    private const uint ApiUid = 1654;
    private const uint ApiGid = 1654;
    private const uint OperatorUid = 2000;
    private const uint OperatorGid = 2000;
    private const int AzamiCerceve = 4096;
    private const byte AckKabul = 0x4B;
    private const byte AckRet = 0x52;
    private const int SolSocket = 1;
    private const int SoPeerCred = 17;
    private static readonly TimeSpan CerceveSuresi = TimeSpan.FromSeconds(5);

    // Host bu sentinel oneklerinden fazlasini bilmez; tam token degeri yalniz operator/API container belleginde yasar.
    private static readonly string[] Sentineller = ["tbp60-wrap-" + "sentinel", "tbp60-role-" + "sentinel"];

    [Fact]
    public async Task TestOnlyPoc_DockerUnixSoketWrappedSecretTeslimi_UretimOnayiDegildir()
    {
        var rol = Environment.GetEnvironmentVariable(IcRolDegiskeni);
        if (rol is null)
        {
            await DisOrkestrasyonAsync();
            return;
        }

        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("TBP60 ic rol yalniz Linux container icinde calisir.");
        if (rol == RolApiCrash)
            await IcApi.CrashRoluAsync();
        else if (rol == RolApiTeslim)
            await IcApi.TeslimRoluAsync();
        else
            Assert.Fail("TBP60 ic rol bilinmiyor.");
    }

    // ---------------- Dis mod: host Testcontainers orkestrasyonu ----------------

    private static async Task DisOrkestrasyonAsync()
    {
        using var toplam = new CancellationTokenSource(TimeSpan.FromMinutes(45));
        var ct = toplam.Token;
        var onEk = "tbp60-teslim-poc-" + Guid.NewGuid().ToString("N")[..12];
        var dockerEndpoint = TestcontainersSettings.OS.DockerEndpointAuthConfig
            ?? throw new InvalidOperationException(
                "TBP-60 Docker teslim PoC'si icin calisan Docker daemon ve erisilebilir endpoint gerekir.");
        using var docker = dockerEndpoint.GetDockerClientBuilder(Guid.NewGuid()).Build();
        var depoKoku = DepoKokunuBul();
        var hacim = new VolumeBuilder().WithName(onEk + "-soket").Build();
        var konteynerler = new List<IContainer>();

        IContainer Kaydet(IContainer konteyner)
        {
            konteynerler.Add(konteyner);
            return konteyner;
        }

        try
        {
            await hacim.CreateAsync(ct);

            // 1) Init: secret yokken (bos volume) socket dizinini 1654:2000 03710 sticky+setgid yapar; yalniz CHOWN/FOWNER/FSETID.
            var init = Kaydet(KonteynerOlustur(onEk + "-init", "0:0", hacim, AccessMode.ReadWrite,
                """
                set -eux
                test -z "$(ls -A /run/tbp-teslim)"
                chown 1654:2000 /run/tbp-teslim
                chmod 3710 /run/tbp-teslim
                # stat %a omits special bits; %A proves sticky+setgid (drwx--s--T) while %a proves 3710.
                test "$(stat -c '%u:%g:%a:%A' /run/tbp-teslim)" = "1654:2000:3710:drwx--s--T"
                echo TBP60_INIT_TAMAM
                """, OperatorOrtami(), capAdd: ["CHOWN", "FOWNER", "FSETID"]));
            await init.StartAsync(ct);
            var initCikis = await init.GetExitCodeAsync(ct);
            var initLog = await LogAsync(init, ct);
            Assert.True(initCikis == 0, $"init cikis {initCikis}:\n{GuvenliKuyruk(initLog)}");
            Assert.Contains("TBP60_INIT_TAMAM", initLog, StringComparison.Ordinal);

            // 2) API crash: private tmpfs sentinel + bagli socket, ardindan PID1 SIGKILL (cleanup calismaz).
            var apiCrash = Kaydet(ApiKonteyneri(onEk + "-api-crash", RolApiCrash, hacim, depoKoku));
            await apiCrash.StartAsync(ct);
            await IsaretBekleAsync(docker, apiCrash, IsaretCrashHazir, TimeSpan.FromMinutes(20), ct);
            ApiDurusuDogrula(await docker.Containers.InspectContainerAsync(apiCrash.Id, ct), hacim.Name);
            await docker.Containers.KillContainerAsync(apiCrash.Id, new ContainerKillParameters { Signal = "SIGKILL" }, ct);
            Assert.Equal(137L, await apiCrash.GetExitCodeAsync(ct));

            // 3) Yeni API container: sentinel yok, stale 1654 socket guvenli temizlenir, yeni listener hazir.
            var apiTeslim = Kaydet(ApiKonteyneri(onEk + "-api-teslim", RolApiTeslim, hacim, depoKoku));
            await apiTeslim.StartAsync(ct);
            await IsaretBekleAsync(docker, apiTeslim, IsaretSoketHazir, TimeSpan.FromMinutes(20), ct);
            ApiDurusuDogrula(await docker.Containers.InspectContainerAsync(apiTeslim.Id, ct), hacim.Name);

            // 4) UID3000:GID3000 dizin traverse edemez (EACCES); API'ye ulasmaz.
            var yabanci = Kaydet(OperatorKonteyneri(onEk + "-op-yabanci", "3000:3000", "yabanci", hacim));
            await OperatorCalistirAsync(docker, yabanci, "3000:3000", ["TBP60_OPERATOR yabanci=EACCES"], ct);

            // 5) UID2000:GID0 (+ek grup 2000) dosya iznini gecer, SO_PEERCRED gid=0 nedeniyle reddedilir.
            var peer = Kaydet(OperatorKonteyneri(onEk + "-op-peer", "2000:0", "peer", hacim, ekGrup: "2000"));
            await OperatorCalistirAsync(docker, peer, "2000:0", ["TBP60_OPERATOR peer=RET"], ct);

            // 6) UID2000:GID2000: ro volume yazma/silme reddi, katı cerceve negatifleri ve tek gecerli teslim.
            var hepsi = Kaydet(OperatorKonteyneri(onEk + "-op-hepsi", "2000:2000", "hepsi", hacim));
            await OperatorCalistirAsync(docker, hepsi, "2000:2000",
            [
                "TBP60_OPERATOR ro_mount=EVET", "TBP60_OPERATOR touch=RET", "TBP60_OPERATOR rm=RET",
                "TBP60_OPERATOR eksik=RET", "TBP60_OPERATOR fazla=RET", "TBP60_OPERATOR yavas=RET",
                "TBP60_OPERATOR uzunluk_sifir=RET", "TBP60_OPERATOR uzunluk_asiri=RET",
                "TBP60_OPERATOR gecersiz_karakter=RET", "TBP60_OPERATOR gecerli=KABUL",
            ], ct);
            await IsaretBekleAsync(docker, apiTeslim, IsaretTuketildi, TimeSpan.FromMinutes(2), ct);

            // 7) Tek basaridan sonra listener kapali ve unlink edilmis: ikinci teslim baglanamaz.
            var ikinci = Kaydet(OperatorKonteyneri(onEk + "-op-ikinci", "2000:2000", "ikinci", hacim));
            await OperatorCalistirAsync(docker, ikinci, "2000:2000", ["TBP60_OPERATOR ikinci=KAPALI"], ct);

            var sinyal = await apiTeslim.ExecAsync(["touch", BitirSinyali], ct);
            Assert.Equal(0L, sinyal.ExitCode);
            Assert.Equal(0L, await apiTeslim.GetExitCodeAsync(ct));

            // 8) Shared volume'da hicbir giris (secret regular file dahil) kalmamali.
            var denetci = Kaydet(KonteynerOlustur(onEk + "-denetci", "1654:1654", hacim, AccessMode.ReadOnly,
                """
                set -eu
                test -z "$(ls -A /run/tbp-teslim)"
                test -z "$(find /run/tbp-teslim -mindepth 1 -type f)"
                echo TBP60_PAYLASILAN_BOS
                """, OperatorOrtami()));
            await denetci.StartAsync(ct);
            Assert.Equal(0L, await denetci.GetExitCodeAsync(ct));
            Assert.Contains("TBP60_PAYLASILAN_BOS", await LogAsync(denetci, ct), StringComparison.Ordinal);

            // 9) Tum container inspect Env/Cmd/Args/Mounts ve loglarinda token/role sentinel plaintext yok.
            foreach (var konteyner in konteynerler)
            {
                var inspect = await docker.Containers.InspectContainerAsync(konteyner.Id, ct);
                SizintiYok(konteyner.Name + " inspect", InspectMetni(inspect));
                SizintiYok(konteyner.Name + " log", await LogAsync(konteyner, ct));
            }
        }
        finally
        {
            foreach (var konteyner in konteynerler)
                await konteyner.DisposeAsync();
            await hacim.DisposeAsync();
        }

        // 10) Testcontainers kaynaklari kaldirdi: bu onekle container/volume kalmamali.
        var kalanKonteynerler = await docker.Containers.ListContainersAsync(new ContainersListParameters
        {
            All = true,
            Filters = new Dictionary<string, IDictionary<string, bool>> { ["name"] = new Dictionary<string, bool> { [onEk] = true } },
        }, ct);
        Assert.Empty(kalanKonteynerler);
        var kalanHacimler = await docker.Volumes.ListAsync(new VolumesListParameters
        {
            Filters = new Dictionary<string, IDictionary<string, bool>> { ["name"] = new Dictionary<string, bool> { [onEk] = true } },
        }, ct);
        Assert.Empty(kalanHacimler.Volumes ?? []);
    }

    private static IContainer ApiKonteyneri(string ad, string rol, IVolume hacim, string depoKoku)
    {
        // Windows kaynak bind'i salt-okunur; /tmp/src temiz kopya, bin/obj silinir, yalniz bu test sinifi kosar.
        const string Betik = """
            set -eu
            umask 077
            mkdir -p /tmp/src /tmp/home
            tar -C /src-ro --exclude=bin --exclude=obj --exclude=TestResults -cf - .editorconfig backend | tar -C /tmp/src -xf -
            find /tmp/src -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} +
            cd /tmp/src/backend
            exec dotnet test tests/Entegrasyon/TupBayiProje.EntegrasyonTests/TupBayiProje.EntegrasyonTests.csproj -c Release --filter "FullyQualifiedName~TupBayiProje.EntegrasyonTests.DockerWrappedSecretTeslimTests" --logger "console;verbosity=normal"
            """;
        var ortam = OperatorOrtami();
        ortam[IcRolDegiskeni] = rol;
        return KonteynerOlustur(ad, $"{ApiUid}:{ApiGid}", hacim, AccessMode.ReadWrite, Betik, ortam, agYok: false,
            ekAyar: p => p.HostConfig!.Tmpfs = new Dictionary<string, string>
            {
                [OzelDizin] = $"uid={ApiUid},gid={ApiGid},mode=0700,noexec,nosuid,nodev,size=1m",
            },
            bagla: b => b.WithBindMount(depoKoku, "/src-ro", AccessMode.ReadOnly));
    }

    private static IContainer OperatorKonteyneri(string ad, string kullanici, string mod, IVolume hacim, string? ekGrup = null) =>
        KonteynerOlustur(ad, kullanici, hacim, AccessMode.ReadOnly,
            $"""
            set -eu
            umask 077
            mkdir -p /tmp/home
            exec dotnet run {OperatorKaynakYolu} -- {mod} 2>/tmp/tbp60-operator-runtime.err
            """,
            OperatorOrtami(),
            ekAyar: ekGrup is null ? null : p => p.HostConfig!.GroupAdd = [ekGrup],
            bagla: b => b.WithResourceMapping(Encoding.UTF8.GetBytes(TeslimOperatorKaynagi.Metin), OperatorKaynakYolu,
                0, 0, UnixFileModes.UserRead | UnixFileModes.GroupRead | UnixFileModes.OtherRead));

    private static IContainer KonteynerOlustur(
        string ad,
        string kullanici,
        IVolume hacim,
        AccessMode hacimErisimi,
        string betik,
        Dictionary<string, string> ortam,
        IList<string>? capAdd = null,
        bool agYok = true,
        Action<CreateContainerParameters>? ekAyar = null,
        Func<ContainerBuilder, ContainerBuilder>? bagla = null)
    {
        var builder = new ContainerBuilder(SdkImaji)
            .WithName(ad)
            .WithEntrypoint("/bin/sh")
            .WithCommand("-c", betik)
            .WithEnvironment(ortam)
            .WithVolumeMount(hacim, PaylasilanDizin, hacimErisimi)
            .WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new HemenHazir(), s => s.WithMode(WaitStrategyMode.OneShot)))
            .WithCreateParameterModifier(p =>
            {
                p.User = kullanici;
                p.HostConfig!.CapDrop = ["ALL"];
                p.HostConfig.CapAdd = capAdd ?? [];
                p.HostConfig.SecurityOpt = ["no-new-privileges:true"];
                p.HostConfig.Privileged = false;
                if (agYok)
                    p.HostConfig.NetworkMode = "none";
                ekAyar?.Invoke(p);
            });
        return (bagla?.Invoke(builder) ?? builder).Build();
    }

    private static Dictionary<string, string> OperatorOrtami() => new(StringComparer.Ordinal)
    {
        ["HOME"] = "/tmp/home",
        ["DOTNET_CLI_HOME"] = "/tmp/home",
        ["NUGET_PACKAGES"] = "/tmp/home/nuget",
        ["DOTNET_NOLOGO"] = "1",
        ["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1",
        ["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1",
        ["DOTNET_DbgEnableMiniDump"] = "0",
        ["DOTNET_EnableCrashReport"] = "0",
    };

    private static async Task OperatorCalistirAsync(
        DockerClient docker, IContainer operatorKonteyneri, string kullanici, string[] beklenenSatirlar, CancellationToken ct)
    {
        await operatorKonteyneri.StartAsync(ct);
        var inspect = await docker.Containers.InspectContainerAsync(operatorKonteyneri.Id, ct);
        GuvenlikDurusuDogrula(inspect, kullanici);
        var baglanti = Assert.Single(inspect.Mounts, m => m.Destination == PaylasilanDizin);
        Assert.False(baglanti.RW);
        Assert.Equal("none", inspect.HostConfig!.NetworkMode);

        using var sure = CancellationTokenSource.CreateLinkedTokenSource(ct);
        sure.CancelAfter(TimeSpan.FromMinutes(5));
        var cikis = await operatorKonteyneri.GetExitCodeAsync(sure.Token);
        var log = await LogAsync(operatorKonteyneri, ct);
        Assert.True(cikis == 0, $"{operatorKonteyneri.Name} cikis {cikis}:\n{GuvenliKuyruk(log)}");
        Assert.Contains("TBP60_OPERATOR kimlik=DOGRU", log, StringComparison.Ordinal);
        foreach (var satir in beklenenSatirlar)
            Assert.Contains(satir, log, StringComparison.Ordinal);
        // Operator stdout'u yalniz sabit sonuc kodlarindan olusur.
        foreach (var satir in log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            Assert.StartsWith("TBP60_OPERATOR ", satir, StringComparison.Ordinal);
    }

    private static void ApiDurusuDogrula(ContainerInspectResponse inspect, string hacimAdi)
    {
        GuvenlikDurusuDogrula(inspect, $"{ApiUid}:{ApiGid}");
        var soketHacmi = Assert.Single(inspect.Mounts, m => m.Destination == PaylasilanDizin);
        Assert.True(soketHacmi.RW);
        Assert.Equal("volume", soketHacmi.Type);
        Assert.Equal(hacimAdi, soketHacmi.Name);
        var kaynak = Assert.Single(inspect.Mounts, m => m.Destination == "/src-ro");
        Assert.False(kaynak.RW);
        var tmpfs = inspect.HostConfig!.Tmpfs![OzelDizin].Split(',');
        foreach (var secenek in new[] { "uid=1654", "gid=1654", "mode=0700", "noexec", "nosuid", "nodev" })
            Assert.Contains(secenek, tmpfs);
    }

    private static void GuvenlikDurusuDogrula(ContainerInspectResponse inspect, string kullanici)
    {
        Assert.Equal(kullanici, inspect.Config!.User);
        Assert.False(kullanici.StartsWith("0:", StringComparison.Ordinal), "API/operator root olamaz.");
        Assert.Contains("ALL", inspect.HostConfig!.CapDrop);
        Assert.True(inspect.HostConfig.CapAdd is null || inspect.HostConfig.CapAdd.Count == 0, "Ek capability olmamali.");
        Assert.Contains(inspect.HostConfig.SecurityOpt, s => s.StartsWith("no-new-privileges", StringComparison.Ordinal));
        Assert.False(inspect.HostConfig.Privileged);
    }

    private static string InspectMetni(ContainerInspectResponse inspect)
    {
        var metin = new StringBuilder();
        metin.AppendJoin('\n', inspect.Config!.Env ?? []).Append('\n');
        metin.AppendJoin('\n', inspect.Config.Cmd ?? []).Append('\n');
        metin.AppendJoin('\n', inspect.Config.Entrypoint ?? []).Append('\n');
        metin.Append(inspect.Path).Append('\n');
        metin.AppendJoin('\n', inspect.Args ?? []).Append('\n');
        foreach (var baglanti in inspect.Mounts ?? [])
            metin.Append(baglanti.Type).Append(' ').Append(baglanti.Name).Append(' ').Append(baglanti.Source).Append(' ').Append(baglanti.Destination).Append('\n');
        metin.AppendJoin('\n', inspect.HostConfig!.Binds ?? []).Append('\n');
        foreach (var (yol, secenek) in inspect.HostConfig.Tmpfs ?? new Dictionary<string, string>())
            metin.Append(yol).Append(' ').Append(secenek).Append('\n');
        foreach (var (anahtar, deger) in inspect.Config.Labels ?? new Dictionary<string, string>())
            metin.Append(anahtar).Append('=').Append(deger).Append('\n');
        return metin.ToString();
    }

    private static void SizintiYok(string kanal, string metin)
    {
        foreach (var sentinel in Sentineller)
            Assert.False(metin.Contains(sentinel, StringComparison.Ordinal), $"{kanal}: sentinel sizintisi.");
    }

    private static async Task<string> LogAsync(IContainer konteyner, CancellationToken ct)
    {
        var (stdout, stderr) = await konteyner.GetLogsAsync(timestampsEnabled: false, ct: ct);
        return stdout + "\n" + stderr;
    }

    private static async Task IsaretBekleAsync(
        DockerClient docker, IContainer konteyner, string isaret, TimeSpan sure, CancellationToken ct)
    {
        var saat = Stopwatch.StartNew();
        while (saat.Elapsed < sure)
        {
            var log = await LogAsync(konteyner, ct);
            if (log.Contains(isaret, StringComparison.Ordinal))
                return;
            var inspect = await docker.Containers.InspectContainerAsync(konteyner.Id, ct);
            if (!inspect.State!.Running)
                Assert.Fail($"{konteyner.Name} {isaret} oncesi durdu:\n{GuvenliKuyruk(log)}");
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
        }
        Assert.Fail($"{konteyner.Name} {isaret} isaretini sure icinde vermedi:\n{GuvenliKuyruk(await LogAsync(konteyner, ct))}");
    }

    // Tani icin son satirlar; sentinel iceren satir (olmamasi gerekir) maskelenir.
    private static string GuvenliKuyruk(string log)
    {
        var satirlar = log.Split('\n');
        return string.Join('\n', satirlar.Skip(Math.Max(0, satirlar.Length - 80)).Select(s =>
            Array.Exists(Sentineller, x => s.Contains(x, StringComparison.Ordinal)) ? "[MASKELI]" : s));
    }

    private static string DepoKokunuBul()
    {
        for (var dizin = new DirectoryInfo(AppContext.BaseDirectory); dizin is not null; dizin = dizin.Parent)
        {
            if (File.Exists(Path.Combine(dizin.FullName, "backend", "TupBayiProje.slnx")))
                return dizin.FullName;
        }
        throw new InvalidOperationException("Depo koku bulunamadi.");
    }

    private sealed class HemenHazir : IWaitUntil
    {
        public Task<bool> UntilAsync(IContainer container) => Task.FromResult(true);
    }

    // ---------------- Ic mod: SDK container icinde API rolu (UID/GID 1654) ----------------

    [SupportedOSPlatform("linux")]
    private static class IcApi
    {
        internal static async Task CrashRoluAsync()
        {
            OrtamDogrula();
            OzelTmpfsDogrula();
            PaylasilanDizinDogrula();
            Assert.False(EskiSoketiTemizle(SoketYolu), "Crash oncesi stale socket beklenmez.");

            var sentinel = GC.AllocateArray<byte>(32, pinned: true);
            try
            {
                RandomNumberGenerator.Fill(sentinel);
                AtomikYayinla(CrashSentineli, sentinel);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(sentinel);
            }

            // Bilincli olarak dispose edilmez: host PID1'i SIGKILL ile oldurur, socket dosyasi stale kalir.
            var dinleyici = DinleyiciAc();
            Isaret(IsaretCrashHazir);
            await Task.Delay(TimeSpan.FromMinutes(15));
            GC.KeepAlive(dinleyici);
            Assert.Fail("TBP60 crash rolu host tarafindan oldurulmeliydi.");
        }

        internal static async Task TeslimRoluAsync()
        {
            OrtamDogrula();
            OzelTmpfsDogrula();
            // Yeni container'in tmpfs'i bostur: onceki crash sentinel'i tasinmaz.
            Assert.Null(TeslimLinuxNative.LDurum(CrashSentineli));
            Assert.Empty(Directory.EnumerateFileSystemEntries(OzelDizin));
            EskiYolNegatifleriniDogrula();
            ReplacementYarisiniDogrula();

            PaylasilanDizinDogrula();
            Assert.True(EskiSoketiTemizle(SoketYolu), "Crash'ten kalan 1654 sahipli stale socket temizlenmeliydi.");
            Directory.CreateDirectory(GelenKutusu, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

            var sayac = new RetSayaci();
            using (var dinleyici = DinleyiciAc())
            {
                Isaret(IsaretSoketHazir);
                await TekTeslimKabulEtAsync(dinleyici, sayac);
            }

            // Tek basaridan sonra listener kapali ve path kaldirilmis olmali; shared dizinde hicbir giris yok.
            if (TeslimLinuxNative.LDurum(SoketYolu) is { } kalan)
            {
                Assert.True(kalan.Tip == TeslimLinuxNative.TipSoket && kalan.Uid == ApiUid, "Beklenmeyen soket yolu.");
                TeslimLinuxNative.Kaldir(SoketYolu);
            }
            Assert.Null(TeslimLinuxNative.LDurum(SoketYolu));
            Assert.Empty(Directory.EnumerateFileSystemEntries(PaylasilanDizin));
            Isaret(IsaretTuketildi);

            var saat = Stopwatch.StartNew();
            while (!File.Exists(BitirSinyali) && saat.Elapsed < TimeSpan.FromMinutes(10))
                await Task.Delay(TimeSpan.FromMilliseconds(500));
            Assert.True(File.Exists(BitirSinyali), "Host bitir sinyali gelmedi.");

            // Ikinci teslim denemesinden sonra da listener/secret dosyasi geri gelmemis olmali.
            Assert.Null(TeslimLinuxNative.LDurum(SoketYolu));
            Assert.Empty(Directory.EnumerateFileSystemEntries(PaylasilanDizin));
            Assert.Empty(Directory.EnumerateFileSystemEntries(GelenKutusu));
            Assert.Equal(1, sayac.Peer);
            Assert.Equal(6, sayac.Cerceve);

            TeslimLinuxNative.Kaldir(RoleIdYolu);
            Directory.Delete(GelenKutusu);
            Assert.Empty(Directory.EnumerateFileSystemEntries(OzelDizin));
        }

        private static void OrtamDogrula()
        {
            TeslimLinuxNative.MimariDogrula();
            Assert.Equal(ApiUid, TeslimLinuxNative.EtkiliUid());
            Assert.Equal(ApiUid, TeslimLinuxNative.GercekUid());
            Assert.Equal(ApiGid, TeslimLinuxNative.EtkiliGid());
            Assert.Equal(ApiGid, TeslimLinuxNative.GercekGid());
            var durum = File.ReadAllLines("/proc/self/status");
            Assert.Equal("0000000000000000", DurumAlani(durum, "CapEff"));
            Assert.Equal("0000000000000000", DurumAlani(durum, "CapPrm"));
            Assert.Equal("0000000000000000", DurumAlani(durum, "CapBnd"));
            Assert.Equal("1", DurumAlani(durum, "NoNewPrivs"));
        }

        private static string DurumAlani(string[] satirlar, string anahtar)
        {
            var satir = Array.Find(satirlar, s => s.StartsWith(anahtar + ":", StringComparison.Ordinal));
            Assert.NotNull(satir);
            return satir[(anahtar.Length + 1)..].Trim();
        }

        // Gercek container tmpfs: mountinfo fstype/secenekleri ve dizin sahibi/modu exact.
        private static void OzelTmpfsDogrula()
        {
            var satir = Array.Find(File.ReadAllLines("/proc/self/mountinfo"), s => s.Split(' ')[4] == OzelDizin);
            Assert.NotNull(satir);
            var alanlar = satir.Split(' ');
            var ayirac = Array.IndexOf(alanlar, "-");
            Assert.True(ayirac > 5, "mountinfo ayiraci yok.");
            Assert.Equal("tmpfs", alanlar[ayirac + 1]);
            var baglama = alanlar[5].Split(',');
            foreach (var secenek in new[] { "rw", "nosuid", "nodev", "noexec" })
                Assert.Contains(secenek, baglama);
            var ust = alanlar[ayirac + 3].Split(',');
            foreach (var secenek in new[] { "mode=700", "uid=1654", "gid=1654" })
                Assert.Contains(secenek, ust);

            var dizin = TeslimLinuxNative.LDurum(OzelDizin);
            Assert.NotNull(dizin);
            Assert.Equal(TeslimLinuxNative.TipDizin, dizin.Value.Tip);
            Assert.Equal(ApiUid, dizin.Value.Uid);
            Assert.Equal(ApiGid, dizin.Value.Gid);
            Assert.Equal(0x1C0u, dizin.Value.Izin); // 0700
        }

        // Shared socket dizini exact: dizin, sahip 1654, grup 2000, mod 03710 sticky+setgid.
        private static void PaylasilanDizinDogrula()
        {
            var dizin = TeslimLinuxNative.LDurum(PaylasilanDizin);
            Assert.NotNull(dizin);
            Assert.Equal(TeslimLinuxNative.TipDizin, dizin.Value.Tip);
            Assert.Equal(ApiUid, dizin.Value.Uid);
            Assert.Equal(OperatorGid, dizin.Value.Gid);
            Assert.Equal(0x7C8u, dizin.Value.Izin); // 03710
        }

        // Onceki path yalniz 1654 sahipli Unix socket ise descriptor/dirfd ile unlink edilir; diger tip/sahip fail-closed.
        private static bool EskiSoketiTemizle(string yol)
        {
            var tam = Path.GetFullPath(yol);
            return TeslimLinuxNative.SocketKaldirGuvende(
                Path.GetDirectoryName(tam)!, Path.GetFileName(tam), ApiUid);
        }

        private static void EskiYolNegatifleriniDogrula()
        {
            var dizin = Path.Combine(OzelDizin, "eski-yol-negatif");
            Directory.CreateDirectory(dizin, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var normal = Path.Combine(dizin, "normal");
            var baglanti = Path.Combine(dizin, "symlink");
            var altDizin = Path.Combine(dizin, "dizin");
            File.WriteAllBytes(normal, [1]);
            File.CreateSymbolicLink(baglanti, normal);
            Directory.CreateDirectory(altDizin);
            foreach (var yol in new[] { normal, baglanti, altDizin })
            {
                Assert.Throws<InvalidOperationException>(() => EskiSoketiTemizle(yol));
                Assert.NotNull(TeslimLinuxNative.LDurum(yol));
            }
            Directory.Delete(dizin, recursive: true);
        }

        // Kontroller arasindaki sentetik replacement'i yakalar; son fstatat ile unlinkat arasindaki
        // yarisi tek basina kanitlamaz. Gercek operatorun ro mount ve sticky dizin siniri ayrica gerekir.
        private static void ReplacementYarisiniDogrula()
        {
            const string ad = "replacement-race.sock";
            var yol = Path.Combine(PaylasilanDizin, ad);
            using var ilk = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            ilk.Bind(new UnixDomainSocketEndPoint(yol));
            ilk.Listen(1);

            Socket? replacement = null;
            try
            {
                var hata = Assert.Throws<InvalidOperationException>(() =>
                    TeslimLinuxNative.SocketKaldirGuvende(PaylasilanDizin, ad, ApiUid, () =>
                    {
                        TeslimLinuxNative.Kaldir(yol);
                        replacement = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                        replacement.Bind(new UnixDomainSocketEndPoint(yol));
                        replacement.Listen(1);
                    }));
                Assert.Contains("degisti", hata.Message, StringComparison.Ordinal);
                Assert.NotNull(TeslimLinuxNative.LDurum(yol));
            }
            finally
            {
                replacement?.Dispose();
                if (TeslimLinuxNative.LDurum(yol) is not null)
                    TeslimLinuxNative.Kaldir(yol);
            }
        }

        private static Socket DinleyiciAc()
        {
            // Bind sirasinda socket dosyasi 0600 dogar; chmod ile 0620 yapilip exact dogrulandiktan sonra listen.
            var dinleyici = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            var eskiMaske = TeslimLinuxNative.UmaskAyarla(0x7F); // 0177
            try
            {
                dinleyici.Bind(new UnixDomainSocketEndPoint(SoketYolu));
            }
            finally
            {
                TeslimLinuxNative.UmaskAyarla(eskiMaske);
            }
            TeslimLinuxNative.IzinAyarla(SoketYolu, 0x190); // 0620
            var durum = TeslimLinuxNative.LDurum(SoketYolu);
            Assert.NotNull(durum);
            Assert.Equal(TeslimLinuxNative.TipSoket, durum.Value.Tip);
            Assert.Equal(ApiUid, durum.Value.Uid);
            Assert.Equal(OperatorGid, durum.Value.Gid);
            Assert.Equal(0x190u, durum.Value.Izin);
            dinleyici.Listen(1);
            return dinleyici;
        }

        private sealed class RetSayaci
        {
            internal int Peer { get; set; }
            internal int Cerceve { get; set; }
        }

        private static async Task TekTeslimKabulEtAsync(Socket dinleyici, RetSayaci sayac)
        {
            using var butce = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            var alinan = GC.AllocateArray<byte>(AzamiCerceve, pinned: true);
            try
            {
                while (sayac.Peer + sayac.Cerceve < 16)
                {
                    using var baglanti = await dinleyici.AcceptAsync(butce.Token);
                    if (!PeerOperatorMu(baglanti))
                    {
                        sayac.Peer++;
                        await AckGonderAsync(baglanti, AckRet);
                        continue;
                    }

                    var uzunluk = await CerceveOkuAsync(baglanti, alinan);
                    if (uzunluk < 0)
                    {
                        CryptographicOperations.ZeroMemory(alinan);
                        sayac.Cerceve++;
                        await AckGonderAsync(baglanti, AckRet);
                        continue;
                    }

                    await TuketVeDogrulaAsync(alinan.AsMemory(0, uzunluk), butce.Token);
                    await AckGonderAsync(baglanti, AckKabul);
                    return;
                }
                Assert.Fail("TBP60 teslim deneme siniri asildi.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(alinan);
            }
        }

        // SO_PEERCRED ham struct ucred { pid, uid, gid }: yalniz uid=2000 ve gid=2000 kabul.
        private static bool PeerOperatorMu(Socket baglanti)
        {
            Span<byte> kimlik = stackalloc byte[12];
            var uzunluk = baglanti.GetRawSocketOption(SolSocket, SoPeerCred, kimlik);
            return uzunluk == 12
                && BinaryPrimitives.ReadUInt32LittleEndian(kimlik[4..]) == OperatorUid
                && BinaryPrimitives.ReadUInt32LittleEndian(kimlik[8..]) == OperatorGid;
        }

        // Tek cerceve: 4 bayt big-endian uzunluk 1..4096, govde [A-Za-z0-9._-], sonra EOF; 5 sn toplam sure.
        private static async Task<int> CerceveOkuAsync(Socket baglanti, byte[] alinan)
        {
            using var sure = new CancellationTokenSource(CerceveSuresi);
            var baslik = new byte[4];
            var fazla = new byte[1];
            try
            {
                if (!await TamOkuAsync(baglanti, baslik, sure.Token))
                    return -1;
                var uzunluk = BinaryPrimitives.ReadUInt32BigEndian(baslik);
                if (uzunluk is < 1 or > AzamiCerceve)
                    return -1;
                if (!await TamOkuAsync(baglanti, alinan.AsMemory(0, (int)uzunluk), sure.Token))
                    return -1;
                if (await baglanti.ReceiveAsync(fazla, SocketFlags.None, sure.Token) != 0)
                    return -1;
                return KarakterlerGecerli(alinan.AsSpan(0, (int)uzunluk)) ? (int)uzunluk : -1;
            }
            catch (Exception hata) when (hata is OperationCanceledException or SocketException)
            {
                return -1;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(fazla);
            }
        }

        private static async Task<bool> TamOkuAsync(Socket baglanti, Memory<byte> hedef, CancellationToken ct)
        {
            var toplam = 0;
            while (toplam < hedef.Length)
            {
                var okunan = await baglanti.ReceiveAsync(hedef[toplam..], SocketFlags.None, ct);
                if (okunan == 0)
                    return false;
                toplam += okunan;
            }
            return true;
        }

        private static bool KarakterlerGecerli(ReadOnlySpan<byte> veri)
        {
            foreach (var b in veri)
            {
                var gecerli = b is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
                    or (byte)'.' or (byte)'_' or (byte)'-';
                if (!gecerli)
                    return false;
            }
            return true;
        }

        private static async Task AckGonderAsync(Socket baglanti, byte kod)
        {
            try
            {
                await baglanti.SendAsync(new[] { kod }, SocketFlags.None);
            }
            catch (SocketException)
            {
                // Karsi taraf kapanmis olabilir; ret yine ret'tir, ack icerigi secret tasimaz.
            }
        }

        // Kabul edilen baytlar string/log yapilmadan private tmpfs'e yayilir; mevcut loader bellekten birebir dogrulanir.
        private static async Task TuketVeDogrulaAsync(ReadOnlyMemory<byte> wrapped, CancellationToken ct)
        {
            var roleId = GC.AllocateArray<byte>(36 + 20, pinned: true);
            var karsilastirma = GC.AllocateArray<byte>(AzamiCerceve, pinned: true);
            var teslimTamamlandi = false;
            try
            {
                SentetikRoleIdUret(roleId);
                AtomikYayinla(RoleIdYolu, roleId);
                AtomikYayinla(WrappedYolu, wrapped.Span);
                DosyaBeklentisiDogrula(WrappedYolu, wrapped.Length);
                DosyaBeklentisiDogrula(RoleIdYolu, roleId.Length);

                using var okuyucu = OpenBaoAppRoleKimlikDosyasi.Olustur(RoleIdYolu, WrappedYolu);
                Assert.True(Esit(await okuyucu.RoleIdOkuAsync(ct), roleId, karsilastirma), "RoleID loader ciktisi uyusmadi.");
                Assert.True(Esit(await okuyucu.WrappedSecretIdTuketAsync(ct), wrapped.Span, karsilastirma), "Wrapped loader ciktisi uyusmadi.");
                var tekrar = await Assert.ThrowsAsync<OpenBaoKimlikDosyasiHatasi>(() => okuyucu.WrappedSecretIdTuketAsync(ct));
                Assert.Equal(OpenBaoKimlikDosyasiHataSinifi.Tekrar, tekrar.Sinif);

                // Loader cleanup'i: wrapped dosya ve gecici dosya kalmaz, inbox bos.
                Assert.Null(TeslimLinuxNative.LDurum(WrappedYolu));
                Assert.Empty(Directory.EnumerateFileSystemEntries(GelenKutusu));
                teslimTamamlandi = true;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(roleId);
                CryptographicOperations.ZeroMemory(karsilastirma);
                if (!teslimTamamlandi)
                {
                    // Assertion/loader hatasinda API container kapanmadan credential dosyalari kalmasin.
                    foreach (var yol in new[] { RoleIdYolu, WrappedYolu })
                    {
                        if (TeslimLinuxNative.LDurum(yol) is not null)
                            TeslimLinuxNative.Kaldir(yol);
                    }
                }
            }
        }

        private static void SentetikRoleIdUret(byte[] hedef)
        {
            var onEk = Encoding.ASCII.GetBytes("tbp60-role-" + "sentinel.");
            onEk.CopyTo(hedef, 0);
            const string Alfabe = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
            RandomNumberGenerator.Fill(hedef.AsSpan(onEk.Length));
            for (var i = onEk.Length; i < hedef.Length; i++)
                hedef[i] = (byte)Alfabe[hedef[i] & 63];
        }

        // Loader string dondurur (mevcut sozlesme); karsilastirma pinned buffer'da sabit zamanli yapilir.
        private static bool Esit(string okunan, ReadOnlySpan<byte> beklenen, byte[] karsilastirma)
        {
            if (okunan.Length != beklenen.Length || okunan.Length > karsilastirma.Length)
                return false;
            var yazilan = Encoding.ASCII.GetBytes(okunan, karsilastirma);
            try
            {
                return CryptographicOperations.FixedTimeEquals(karsilastirma.AsSpan(0, yazilan), beklenen);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(karsilastirma);
            }
        }

        // OpenBaoAppRoleKimlikDosyasi beklentisi: sahip 1654, regular, nlink 1, mod 0600.
        private static void DosyaBeklentisiDogrula(string yol, int boyut)
        {
            var durum = TeslimLinuxNative.LDurum(yol);
            Assert.NotNull(durum);
            Assert.Equal(TeslimLinuxNative.TipNormalDosya, durum.Value.Tip);
            Assert.Equal(ApiUid, durum.Value.Uid);
            Assert.Equal(1UL, durum.Value.LinkSayisi);
            Assert.Equal(0x180u, durum.Value.Izin);
            Assert.Equal(boyut, durum.Value.Boyut);
        }

        // Ayni dizinde O_CREAT|O_EXCL 0600 gecici dosya, tamponsuz yazim + fsync, ardindan RENAME_NOREPLACE.
        private static void AtomikYayinla(string hedef, ReadOnlySpan<byte> veri)
        {
            var gecici = Path.Combine(Path.GetDirectoryName(hedef)!, "." + Path.GetFileName(hedef) + "." + Guid.NewGuid().ToString("N"));
            try
            {
                using (var dosya = new FileStream(gecici, new FileStreamOptions
                {
                    Mode = FileMode.CreateNew,
                    Access = FileAccess.Write,
                    Share = FileShare.None,
                    BufferSize = 0,
                    UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
                }))
                {
                    dosya.Write(veri);
                    dosya.Flush(flushToDisk: true);
                }
                TeslimLinuxNative.UzerineYazmadanTasi(gecici, hedef);
            }
            finally
            {
                if (TeslimLinuxNative.LDurum(gecici) is not null)
                    TeslimLinuxNative.Kaldir(gecici);
            }
        }

        // Yalniz sabit marker; container log'u PID1 stdout'udur.
        private static void Isaret(string sabit)
        {
            using var cikti = new FileStream("/proc/1/fd/1", FileMode.Open, FileAccess.Write);
            cikti.Write(Encoding.ASCII.GetBytes(sabit + "\n"));
            cikti.Flush();
        }
    }
}
