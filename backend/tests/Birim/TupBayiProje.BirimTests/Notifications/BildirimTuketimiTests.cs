using TupBayiProje.Moduller.Notifications.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Notifications;

// Sozlesme 5.2/5.3: tuketim claim'i lease'lidir; terminal durumlardan
// cikis ve erken yeniden sahiplenme reddedilir.
public sealed class BildirimTuketimiTests
{
    private static readonly DateTimeOffset Simdi = new(2026, 12, 26, 10, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Kilit = TimeSpan.FromMinutes(5);
    private static readonly Guid OlayId = Guid.Parse("019b8f00-0000-7000-8000-0000000000bb");

    [Fact]
    public void ClaimOlustur_IsleniyorVeIlkDeneme()
    {
        var tuketim = BildirimTuketimi.ClaimOlustur(OlayId, "teslimat_olay", Simdi, Kilit);

        Assert.Equal(BildirimTuketimDurumu.Isleniyor, tuketim.Durum);
        Assert.Equal(1, tuketim.DenemeSayisi);
        Assert.Equal(Simdi + Kilit, tuketim.KilitZamani);
    }

    [Fact]
    public void YenidenKilitle_LeaseDolunca_DenemeArtar()
    {
        var tuketim = BildirimTuketimi.ClaimOlustur(OlayId, "teslimat_olay", Simdi, Kilit);
        var sonra = Simdi + Kilit + TimeSpan.FromSeconds(1);

        tuketim.YenidenKilitle(sonra, Kilit);

        Assert.Equal(2, tuketim.DenemeSayisi);
        Assert.Equal(sonra + Kilit, tuketim.KilitZamani);
    }

    [Fact]
    public void YenidenKilitle_LeaseDolmadan_Reddedilir()
    {
        var tuketim = BildirimTuketimi.ClaimOlustur(OlayId, "teslimat_olay", Simdi, Kilit);

        var hata = Assert.Throws<InvalidOperationException>(
            () => tuketim.YenidenKilitle(Simdi + TimeSpan.FromMinutes(1), Kilit));
        Assert.StartsWith("BILDIRIM_DURUM_GECERSIZ", hata.Message);
    }

    [Fact]
    public void TerminalKayitlar_YenidenKilitlenemez()
    {
        var islendi = BildirimTuketimi.ClaimOlustur(OlayId, "teslimat_olay", Simdi, Kilit);
        islendi.IslendiIsaretle(Simdi);
        var karantina = BildirimTuketimi.ClaimOlustur(OlayId, "teslimat_olay", Simdi, Kilit);
        karantina.KarantinayaAt("RETRY_TUKENDI", Simdi);
        var sonra = Simdi + Kilit + TimeSpan.FromSeconds(1);

        Assert.Throws<InvalidOperationException>(() => islendi.YenidenKilitle(sonra, Kilit));
        Assert.Throws<InvalidOperationException>(() => karantina.YenidenKilitle(sonra, Kilit));
        Assert.Throws<InvalidOperationException>(() => islendi.IslendiIsaretle(sonra));
        Assert.Throws<InvalidOperationException>(() => karantina.IslendiIsaretle(sonra));
        Assert.Equal("RETRY_TUKENDI", karantina.SonHata);
    }
}
