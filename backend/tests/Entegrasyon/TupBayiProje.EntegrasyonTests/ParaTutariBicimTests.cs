using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TupBayiProje.Api;
using TupBayiProje.Moduller.Tenancy.Domain;
using TupBayiProje.Moduller.Tenancy.Uygulama;
using Xunit;

namespace TupBayiProje.EntegrasyonTests;

// contracts/openapi.json ParaTutari.tutar deseni: tam iki ondalik, gruplama
// yok. Istek sinirinin tek para cozucusu bu bicimi zorunlu tutar; aksi
// halde kurus alti tutar dort ondalik saklayan deftere girer.
public sealed class ParaTutariBicimTests
{
    [Theory]
    [InlineData("0.00")]
    [InlineData("10.00")]
    [InlineData("1234567.89")]
    [InlineData("-5.00")] // Sozlesme deseni isareti kabul eder; isaret kuralini alana gore uc veya domain koyar.
    public void ParaCoz_SozlesmeBicimi_DegeriAynenCozer(string metin)
    {
        Assert.True(Coz(metin, out var tutar));
        Assert.Equal(metin, tutar.ToString("0.00", CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("10.005")]
    [InlineData("10.000")]
    [InlineData("10.0")]
    [InlineData("10")]
    [InlineData("1,000.00")]
    [InlineData("+10.00")]
    [InlineData("010.00")]
    [InlineData(".50")]
    [InlineData(" 10.00")]
    [InlineData("10.00\n")] // .NET'te '$' sondaki satir sonunu da esler.
    [InlineData(null)]
    [InlineData("99999999999999999999999999999999.99")] // decimal sinirini asar.
    public void ParaCoz_SozlesmeDisiBicim_Reddeder(string? metin)
    {
        Assert.False(Coz(metin, out _));
    }

    // Ust sinir sozlesmede yazmaz; tutar sutunlari numeric(19,4), yani en
    // fazla 15 tam hane tasir.
    [Theory]
    [InlineData("999999999999999.99", true)]
    [InlineData("-999999999999999.99", true)]
    [InlineData("1000000000000000.00", false)]
    [InlineData("-1000000000000000.00", false)]
    public void ParaCoz_VeriSiniri_OnBesTamHaneyeKadarKabulEder(string metin, bool kabul)
    {
        Assert.Equal(kabul, Coz(metin, out _));
    }

    [Fact]
    public void SayisalSinirYaniti_UyariTenantVeTraceIdTasir()
    {
        // Dolmus toplam bir tenant'in gecerli isteklerini de reddettirir;
        // uyaridan hangi tenant oldugu bulunabilmelidir.
        using var kayitlar = new KayitToplayici();
        var tenant = Tenant.Olustur();
        var baglam = new DefaultHttpContext
        {
            TraceIdentifier = "iz-1",
            RequestServices = new ServiceCollection()
                .AddLogging(log => log.AddProvider(kayitlar)).BuildServiceProvider(),
        };
        baglam.Features.Set(SentetikTenantBaglamiCozucu.Coz(tenant));

        TenantUcYardimcilari.SayisalSinirYaniti(baglam);

        Assert.Contains("Warning", kayitlar.TumMetin, StringComparison.Ordinal);
        Assert.Contains("iz-1", kayitlar.TumMetin, StringComparison.Ordinal);
        Assert.Contains(tenant.Id.ToString(), kayitlar.TumMetin, StringComparison.Ordinal);
    }

    [Fact]
    public void SozlesmeDeseni_BuTablonunVarsaydigiDesendir()
    {
        // ParaCoz deseni elle tasir; sozlesme degisirse bu test kirilir ve
        // cozucu ile yukaridaki tablolar birlikte guncellenir.
        var dizin = new DirectoryInfo(AppContext.BaseDirectory);
        while (dizin is not null && !File.Exists(Path.Combine(dizin.FullName, "contracts", "openapi.json")))
        {
            dizin = dizin.Parent;
        }

        Assert.NotNull(dizin);
        using var sozlesme = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(dizin.FullName, "contracts", "openapi.json")));
        Assert.Equal(
            @"^-?(0|[1-9][0-9]*)\.[0-9]{2}$",
            sozlesme.RootElement.GetProperty("components").GetProperty("schemas")
                .GetProperty("ParaTutari").GetProperty("properties")
                .GetProperty("tutar").GetProperty("pattern").GetString());
    }

    private static bool Coz(string? metin, out decimal tutar) =>
        TenantUcYardimcilari.ParaCoz(
            new TenantUcYardimcilari.ParaTutari(metin, TenantUcYardimcilari.TekParaBirimi), out tutar);
}
