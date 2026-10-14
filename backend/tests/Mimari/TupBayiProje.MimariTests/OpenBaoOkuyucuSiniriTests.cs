using System.Reflection;
using System.Runtime.CompilerServices;
using TupBayiProje.Moduller.Tenancy.Altyapi;
using Xunit;

namespace TupBayiProje.MimariTests;

public sealed class OpenBaoOkuyucuSiniriTests
{
    [Fact]
    public void HamOkuyucuPublicDegildir_ApiFriendDegildir()
    {
        var assembly = typeof(MasterVeritabaniBaglami).Assembly;
        Assert.Null(assembly.GetExportedTypes().SingleOrDefault(tip => tip.Name == "OpenBaoTenantSecretOkuyucu"));
        Assert.DoesNotContain(assembly.GetCustomAttributes<InternalsVisibleToAttribute>(),
            nitelik => nitelik.AssemblyName == "TupBayiProje.Api");
    }

    [Fact]
    public void SahteHttpHandlerFabrikasiUrunKaynaklarindaCagrilamaz()
    {
        var dizin = new DirectoryInfo(AppContext.BaseDirectory);
        while (dizin is not null && !File.Exists(Path.Combine(dizin.FullName, "TupBayiProje.slnx")))
        {
            dizin = dizin.Parent;
        }

        var kaynakKoku = Path.Combine(dizin?.FullName ?? throw new InvalidOperationException("Backend koku bulunamadi."), "src");
        var ihlaller = Directory.EnumerateFiles(kaynakKoku, "*.cs", SearchOption.AllDirectories)
            .Where(dosya => !dosya.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(parca => parca is "bin" or "obj"))
            .Where(dosya => File.ReadAllText(dosya).Contains(".TestIcinOlustur(", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(ihlaller);
    }
}
