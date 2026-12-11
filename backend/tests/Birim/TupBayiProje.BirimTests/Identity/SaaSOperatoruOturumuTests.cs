using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class SaaSOperatoruOturumuTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Omur = TimeSpan.FromHours(8);

    [Fact]
    public void Baslat_BelirteciSaklamazYalnizOzetiniTutar()
    {
        var operatorId = Guid.CreateVersion7();

        var (oturum, belirtec) = SaaSOperatoruOturumu.Baslat(operatorId, Simdi, Omur);

        Assert.Equal(7, oturum.Id.Version);
        Assert.Equal(operatorId, oturum.OperatorId);
        Assert.True(belirtec.Length >= 43);
        Assert.Equal(32, oturum.BelirtecOzeti.Length);
        Assert.Equal(SaaSOperatoruOturumu.BelirtecOzetiHesapla(belirtec), oturum.BelirtecOzeti);
        Assert.Equal(Simdi + Omur, oturum.SonaErmeZamani);
    }

    [Fact]
    public void GecerliMi_SuresiIcindeVeIptalsiz_Gecerlidir()
    {
        var (oturum, _) = SaaSOperatoruOturumu.Baslat(Guid.CreateVersion7(), Simdi, Omur);

        Assert.True(oturum.GecerliMi(Simdi));
        Assert.False(oturum.GecerliMi(Simdi + Omur));
    }

    [Fact]
    public void IptalEt_OturumuKaliciOlarakGecersizKilarVeIlkZamaniKorur()
    {
        var (oturum, _) = SaaSOperatoruOturumu.Baslat(Guid.CreateVersion7(), Simdi, Omur);

        oturum.IptalEt(Simdi.AddMinutes(5));
        oturum.IptalEt(Simdi.AddMinutes(10));

        Assert.False(oturum.GecerliMi(Simdi.AddMinutes(6)));
        Assert.Equal(Simdi.AddMinutes(5), oturum.IptalZamani);
    }

    [Fact]
    public void Baslat_BosOperatorVeyaPozitifOlmayanOmur_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => SaaSOperatoruOturumu.Baslat(Guid.Empty, Simdi, Omur));
        Assert.Throws<ArgumentOutOfRangeException>(() => SaaSOperatoruOturumu.Baslat(Guid.CreateVersion7(), Simdi, TimeSpan.Zero));
    }
}
