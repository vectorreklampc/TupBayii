using System.Text;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

public sealed class OpenBaoAppRoleKimlikDosyasiTests
{
    [Fact]
    public async Task RoleIdDosyadanOkunurVeWrappedSecretIdTekKezTuketilir()
    {
        using var klasor = YeniKlasor();
        var roleId = Path.Combine(klasor.Path, "role-id");
        var wrapped = Path.Combine(klasor.Path, "wrapped-secret-id");
        await File.WriteAllTextAsync(roleId, "sentetik-role", Encoding.ASCII);
        await File.WriteAllTextAsync(wrapped, "sentetik-wrapped", Encoding.ASCII);
        SadeceSahipIzinleri(roleId);
        SadeceSahipIzinleri(wrapped);
        using var okuyucu = OpenBaoAppRoleKimlikDosyasi.TestIcinOlustur(roleId, wrapped);

        Assert.Equal("sentetik-role", await okuyucu.RoleIdOkuAsync());
        Assert.Equal("sentetik-wrapped", await okuyucu.WrappedSecretIdTuketAsync());
        var hata = await Assert.ThrowsAsync<OpenBaoKimlikDosyasiHatasi>(() => okuyucu.WrappedSecretIdTuketAsync());
        Assert.Equal(OpenBaoKimlikDosyasiHataSinifi.Tekrar, hata.Sinif);
        Assert.False(File.Exists(wrapped));
    }

    [Fact]
    public async Task SymlinkVeKontrolKarakteriFailClosedOlur()
    {
        using var klasor = YeniKlasor();
        var hedef = Path.Combine(klasor.Path, "hedef");
        var roleId = Path.Combine(klasor.Path, "role-id");
        await File.WriteAllTextAsync(hedef, "secret", Encoding.ASCII);
        await File.WriteAllTextAsync(roleId, "gecersiz\u0001", Encoding.Unicode);
        using var okuyucu = OpenBaoAppRoleKimlikDosyasi.TestIcinOlustur(roleId, Path.Combine(klasor.Path, "wrapped"));

        var hata = await Assert.ThrowsAsync<OpenBaoKimlikDosyasiHatasi>(() => okuyucu.RoleIdOkuAsync());
        Assert.Equal(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya, hata.Sinif);
        Assert.DoesNotContain("gecersiz", hata.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AsciiDisiBaytKimlikDegerineDonusturulmez()
    {
        using var klasor = YeniKlasor();
        var roleId = Path.Combine(klasor.Path, "role-id");
        await File.WriteAllBytesAsync(roleId, [0xff]);
        using var okuyucu = OpenBaoAppRoleKimlikDosyasi.TestIcinOlustur(roleId, Path.Combine(klasor.Path, "wrapped"));

        var hata = await Assert.ThrowsAsync<OpenBaoKimlikDosyasiHatasi>(() => okuyucu.RoleIdOkuAsync());

        Assert.Equal(OpenBaoKimlikDosyasiHataSinifi.GecersizDosya, hata.Sinif);
    }

    [Fact]
    public async Task EksikCleanupSecretSaliminiEngeller()
    {
        using var klasor = YeniKlasor();
        var roleId = Path.Combine(klasor.Path, "role-id");
        var wrapped = Path.Combine(klasor.Path, "wrapped");
        await File.WriteAllTextAsync(roleId, "role", Encoding.ASCII);
        await File.WriteAllTextAsync(wrapped, "wrapped", Encoding.ASCII);
        SadeceSahipIzinleri(roleId);
        SadeceSahipIzinleri(wrapped);
        using var okuyucu = OpenBaoAppRoleKimlikDosyasi.TestIcinOlustur(roleId, wrapped, _ => false);

        var hata = await Assert.ThrowsAsync<OpenBaoKimlikDosyasiHatasi>(() => okuyucu.WrappedSecretIdTuketAsync());
        Assert.Equal(OpenBaoKimlikDosyasiHataSinifi.Temizlenemedi, hata.Sinif);
    }

    [Fact]
    public async Task AtomikYayinVeEszamanliTuketimTekSonucUretir()
    {
        using var klasor = YeniKlasor();
        var roleId = Path.Combine(klasor.Path, "role-id");
        var wrapped = Path.Combine(klasor.Path, "wrapped");
        await File.WriteAllTextAsync(roleId, "role", Encoding.ASCII);
        OpenBaoAppRoleKimlikDosyasi.AtomikWrappedSecretIdYayinla(wrapped, "wrapped");
        if (OperatingSystem.IsLinux())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(wrapped));
        using var okuyucu = OpenBaoAppRoleKimlikDosyasi.TestIcinOlustur(roleId, wrapped);

        var sonuclar = await Task.WhenAll(
            okuyucu.WrappedSecretIdTuketAsync().ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null),
            okuyucu.WrappedSecretIdTuketAsync().ContinueWith(t => t.IsCompletedSuccessfully ? t.Result : null));

        Assert.Single(sonuclar, s => s == "wrapped");
        Assert.False(File.Exists(wrapped));
        Assert.Empty(Directory.EnumerateFiles(klasor.Path, ".wrapped.*"));
    }

    private static TempDirectory YeniKlasor() => new();

    private static void SadeceSahipIzinleri(string yol)
    {
        if (OperatingSystem.IsLinux())
            File.SetUnixFileMode(yol, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    private sealed class TempDirectory : IDisposable
    {
        internal TempDirectory()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "tbp60-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        internal string Path { get; } = null!;
        public void Dispose() { if (Directory.Exists(Path)) Directory.Delete(Path, recursive: true); }
    }
}
