using Xunit;

namespace TupBayiProje.MimariTests;

public sealed class YerelOpenBaoComposeSozlesmesiTests
{
    [Fact]
    public void OpenBaoOverride_GuvenliPilotSinirlariniKorur()
    {
        var koku = DepoKokunuBul();
        var compose = File.ReadAllText(Path.Combine(koku, "infrastructure", "local", "compose.openbao.yaml"));
        var hcl = File.ReadAllText(Path.Combine(koku, "infrastructure", "local", "openbao", "tbp.hcl"));

        Assert.Contains("openbao/openbao@sha256:", compose, StringComparison.Ordinal);
        Assert.Contains("entrypoint: [\"bao\"]", compose, StringComparison.Ordinal);
        Assert.Contains("command: [\"server\", \"-config=/openbao/config/tbp.hcl\"]", compose, StringComparison.Ordinal);
        Assert.Contains("user: \"100:1000\"", compose, StringComparison.Ordinal);
        Assert.Matches(@"openbao/openbao@sha256:[0-9a-f]{64}", compose);
        Assert.Contains("profiles: [\"openbao\"]", compose, StringComparison.Ordinal);
        Assert.Contains("read_only: true", compose, StringComparison.Ordinal);
        Assert.Contains("cap_drop: [\"ALL\"]", compose, StringComparison.Ordinal);
        Assert.Contains("no-new-privileges:true", compose, StringComparison.Ordinal);
        Assert.Contains("internal: true", compose, StringComparison.Ordinal);
        Assert.Contains("create_host_path: false", compose, StringComparison.Ordinal);
        Assert.Contains("read_only: true", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("ports:", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("TOKEN", compose, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("SECRET_ID", compose, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("UNSEAL", compose, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("tls_disable = false", hcl, StringComparison.Ordinal);
        Assert.Contains("tls_min_version = \"tls12\"", hcl, StringComparison.Ordinal);
        Assert.Contains("tls_max_version = \"tls13\"", hcl, StringComparison.Ordinal);
        Assert.Contains("log_raw = \"false\"", hcl, StringComparison.Ordinal);
        Assert.Contains("hmac_accessor = \"true\"", hcl, StringComparison.Ordinal);
        Assert.Contains("audit \"file\" \"tbp-audit\"", hcl, StringComparison.Ordinal);
        Assert.DoesNotContain("dev_mode", hcl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("-dev", compose, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("tls_skip_verify", hcl, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void OpenBaoTlsDizini_GitIgnoreIleKapsanir()
    {
        var gitignore = File.ReadAllText(Path.Combine(DepoKokunuBul(), ".gitignore"));
        Assert.Contains("infrastructure/local/openbao/tls/", gitignore, StringComparison.Ordinal);
    }

    [Fact]
    public void ApiVeOperator_TeslimSiniriniKanitlar()
    {
        var compose = File.ReadAllText(Path.Combine(DepoKokunuBul(), "infrastructure", "local", "compose.openbao.yaml"));

        Assert.Contains("dockerfile: infrastructure/local/Dockerfile.api", compose, StringComparison.Ordinal);
        Assert.Contains("user: \"1654:1654\"", compose, StringComparison.Ordinal);
        Assert.Contains("/run/tbp-private:rw,noexec,nosuid,nodev,uid=1654,gid=1654,mode=700", compose, StringComparison.Ordinal);
        Assert.Contains("TenantSecret__DeliveryEnabled: \"true\"", compose, StringComparison.Ordinal);
        Assert.Contains("/run/tbp-teslim", compose, StringComparison.Ordinal);
        Assert.Contains("dockerfile: infrastructure/local/Dockerfile.operator", compose, StringComparison.Ordinal);
        Assert.Contains("user: \"2000:2000\"", compose, StringComparison.Ordinal);
        Assert.Contains("network_mode: none", compose, StringComparison.Ordinal);
        Assert.Contains("api_teslim:/run/tbp-teslim:ro", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("SECRET_ID:", compose, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ROLE_ID:", compose, StringComparison.OrdinalIgnoreCase);
    }

    private static string DepoKokunuBul()
    {
        var dizin = new DirectoryInfo(AppContext.BaseDirectory);
        while (dizin is not null && !File.Exists(Path.Combine(dizin.FullName, "TupBayiProje.slnx")))
            dizin = dizin.Parent;

        return dizin?.Parent?.FullName
            ?? throw new InvalidOperationException("Repo koku bulunamadi.");
    }
}
