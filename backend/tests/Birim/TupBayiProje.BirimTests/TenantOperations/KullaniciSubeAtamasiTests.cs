using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-88 / SOT-OPS-003: tenant kullanici referansi ve sube atamasi domain kurallari.
public sealed class KullaniciSubeAtamasiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 12, 14, 0, 0, TimeSpan.Zero);
    private static readonly Guid IsletmeId = Guid.CreateVersion7();
    private static readonly Guid SubeId = Guid.CreateVersion7();
    private static readonly Guid KullaniciId = Guid.CreateVersion7();

    [Fact]
    public void Olustur_V7KimlikVeAlanlariAtar()
    {
        var atama = KullaniciSubeAtamasi.Olustur(IsletmeId, SubeId, KullaniciId, Simdi);

        Assert.NotEqual(Guid.Empty, atama.Id);
        Assert.Equal(7, atama.Id.Version);
        Assert.Equal(IsletmeId, atama.IsletmeId);
        Assert.Equal(SubeId, atama.SubeId);
        Assert.Equal(KullaniciId, atama.KullaniciId);
        Assert.Equal(Simdi, atama.OlusturmaZamani);
        Assert.Null(atama.PasiflestirmeZamani);
        Assert.True(atama.AktifMi);
    }

    [Fact]
    public void Olustur_BosIsletmeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => KullaniciSubeAtamasi.Olustur(Guid.Empty, SubeId, KullaniciId, Simdi));

    [Fact]
    public void Olustur_BosSubeKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => KullaniciSubeAtamasi.Olustur(IsletmeId, Guid.Empty, KullaniciId, Simdi));

    [Fact]
    public void Olustur_BosKullaniciKimligi_Reddeder() =>
        Assert.Throws<ArgumentException>(
            () => KullaniciSubeAtamasi.Olustur(IsletmeId, SubeId, Guid.Empty, Simdi));

    [Fact]
    public void Pasiflestir_TekrarCagri_IlkZamaniKorur()
    {
        var atama = KullaniciSubeAtamasi.Olustur(IsletmeId, SubeId, KullaniciId, Simdi);
        var ilk = Simdi.AddMinutes(1);
        var ikinci = Simdi.AddMinutes(2);

        atama.Pasiflestir(ilk);
        atama.Pasiflestir(ikinci);

        Assert.Equal(ilk, atama.PasiflestirmeZamani);
        Assert.False(atama.AktifMi);
    }
}
