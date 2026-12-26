using TupBayiProje.Moduller.Notifications.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.Notifications;

// Sozlesme 5.1: yalniz registry'deki olay ve surumler sablon cozer;
// bilinmeyen olay sessizce islenemez, kararli hata verir.
public sealed class BildirimSablonuTests
{
    private static readonly Guid KaynakId = Guid.Parse("019b8f00-0000-7000-8000-0000000000aa");

    [Theory]
    [InlineData("DeliveryAttemptFailed")]
    [InlineData("DayCloseDifferenceDetected")]
    public void IcerikCoz_TanimliOlay_RevBirIleIcerikDoner(string olayAdi)
    {
        var icerik = BildirimSablonu.IcerikCoz(olayAdi, 1, KaynakId);

        Assert.False(string.IsNullOrWhiteSpace(icerik.Baslik));
        Assert.False(string.IsNullOrWhiteSpace(icerik.Govde));
        Assert.StartsWith("/", icerik.Hedef);
    }

    [Fact]
    public void IcerikCoz_BilinmeyenOlay_KararliHata()
    {
        var hata = Assert.Throws<InvalidOperationException>(
            () => BildirimSablonu.IcerikCoz("LicenseGraceStarted", 1, KaynakId));
        Assert.StartsWith("BILDIRIM_OLAY_BILINMIYOR", hata.Message);
    }

    [Fact]
    public void IcerikCoz_TanimliAdBilinmeyenSurum_KararliHata()
    {
        var hata = Assert.Throws<InvalidOperationException>(
            () => BildirimSablonu.IcerikCoz("DeliveryAttemptFailed", 2, KaynakId));
        Assert.StartsWith("BILDIRIM_OLAY_BILINMIYOR", hata.Message);
    }
}
