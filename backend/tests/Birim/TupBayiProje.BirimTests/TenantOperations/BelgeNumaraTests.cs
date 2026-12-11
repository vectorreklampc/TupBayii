using TupBayiProje.Moduller.TenantOperations.Domain;
using Xunit;

namespace TupBayiProje.BirimTests.TenantOperations;

// TBP-91 / SOT sozlesmesi 2 madde: insan okunabilir belge numarasi
// "{ONEK}-{YYYY}-{NNNNNN}" formatindadir; tur sozlugu kapali ve tektir.
public sealed class BelgeNumaraTests
{
    [Theory]
    [InlineData(BelgeTuru.Satis, "SAT")]
    [InlineData(BelgeTuru.Siparis, "ORD")]
    [InlineData(BelgeTuru.Tahsilat, "TAH")]
    [InlineData(BelgeTuru.Iade, "IA")]
    [InlineData(BelgeTuru.Duzeltme, "DUZ")]
    public void Onek_KapaliKumePrefixDoner(BelgeTuru tur, string beklenen) =>
        Assert.Equal(beklenen, tur.Onek());

    [Fact]
    public void Onek_BilinmeyenTur_Reddeder() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => ((BelgeTuru)99).Onek());

    [Theory]
    [InlineData("SAT", BelgeTuru.Satis)]
    [InlineData("ORD", BelgeTuru.Siparis)]
    [InlineData("TAH", BelgeTuru.Tahsilat)]
    [InlineData("IA", BelgeTuru.Iade)]
    [InlineData("DUZ", BelgeTuru.Duzeltme)]
    public void OnektenTure_TumPrefixleriEsler(string onek, BelgeTuru beklenen)
    {
        Assert.Equal(beklenen, onek.OnektenTure());
        Assert.Equal(onek, beklenen.Onek());
    }

    [Fact]
    public void OnektenTure_BilinmeyenPrefix_Reddeder() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => "XYZ".OnektenTure());

    [Fact]
    public void NumaraMetni_KanonikFormattaUretir() =>
        Assert.Equal("ORD-2026-000124", BelgeNumaraSayaci.NumaraMetni(BelgeTuru.Siparis, 2026, 124));

    [Fact]
    public void NumaraMetni_SiraHanesiniDoldurur() =>
        Assert.Equal("TAH-2026-000042", BelgeNumaraSayaci.NumaraMetni(BelgeTuru.Tahsilat, 2026, 42));

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void NumaraMetni_SifirVeyaNegatifSira_Reddeder(long sira) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BelgeNumaraSayaci.NumaraMetni(BelgeTuru.Satis, 2026, sira));

    [Theory]
    [InlineData(0)]
    [InlineData(10000)]
    public void NumaraMetni_GecersizYil_Reddeder(int yil) =>
        Assert.Throws<ArgumentOutOfRangeException>(
            () => BelgeNumaraSayaci.NumaraMetni(BelgeTuru.Satis, yil, 1));
}
