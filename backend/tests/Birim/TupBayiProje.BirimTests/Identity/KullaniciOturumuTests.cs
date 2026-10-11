using TupBayiProje.Moduller.Identity.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Identity;

public sealed class KullaniciOturumuTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Omur = TimeSpan.FromHours(8);

    [Fact]
    public void Baslat_BelirteciSaklamazYalnizOzetiniTutar()
    {
        var (oturum, belirtec) = KullaniciOturumu.Baslat(Guid.CreateVersion7(), Simdi, Omur);

        Assert.Equal(7, oturum.Id.Version);
        Assert.True(belirtec.Length >= 43);
        Assert.Equal(32, oturum.BelirtecOzeti.Length);
        Assert.Equal(KullaniciOturumu.BelirtecOzetiHesapla(belirtec), oturum.BelirtecOzeti);
        Assert.Equal(Simdi + Omur, oturum.SonaErmeZamani);
    }

    [Fact]
    public void Baslat_HerOturumFarkliBelirtecUretir()
    {
        var kullaniciId = Guid.CreateVersion7();

        Assert.NotEqual(
            KullaniciOturumu.Baslat(kullaniciId, Simdi, Omur).Belirtec,
            KullaniciOturumu.Baslat(kullaniciId, Simdi, Omur).Belirtec);
    }

    [Fact]
    public void GecerliMi_SuresiIcindeVeIptalsiz_Gecerlidir()
    {
        var (oturum, _) = KullaniciOturumu.Baslat(Guid.CreateVersion7(), Simdi, Omur);

        Assert.True(oturum.GecerliMi(Simdi));
        Assert.False(oturum.GecerliMi(Simdi + Omur));
    }

    [Fact]
    public void IptalEt_OturumuKaliciOlarakGecersizKilarVeIlkZamaniKorur()
    {
        var (oturum, _) = KullaniciOturumu.Baslat(Guid.CreateVersion7(), Simdi, Omur);

        oturum.IptalEt(Simdi.AddMinutes(5));
        oturum.IptalEt(Simdi.AddMinutes(10));

        Assert.False(oturum.GecerliMi(Simdi.AddMinutes(6)));
        Assert.Equal(Simdi.AddMinutes(5), oturum.IptalZamani);
    }

    [Fact]
    public void Baslat_YerelSaatDilimi_UtcOlarakSaklar()
    {
        var yerel = new DateTimeOffset(2026, 10, 11, 15, 0, 0, TimeSpan.FromHours(3));

        var (oturum, _) = KullaniciOturumu.Baslat(Guid.CreateVersion7(), yerel, Omur);

        Assert.Equal(TimeSpan.Zero, oturum.BaslangicZamani.Offset);
        Assert.Equal(Simdi, oturum.BaslangicZamani);
    }

    [Fact]
    public void Baslat_BosKullaniciVeyaPozitifOlmayanOmur_Reddeder()
    {
        Assert.Throws<ArgumentException>(() => KullaniciOturumu.Baslat(Guid.Empty, Simdi, Omur));
        Assert.Throws<ArgumentOutOfRangeException>(() => KullaniciOturumu.Baslat(Guid.CreateVersion7(), Simdi, TimeSpan.Zero));
    }
}
