using TupBayiProje.Moduller.Reporting.Altyapi;
using Xunit;

namespace TupBayiProje.BirimTests.Reporting;

// TBP-184: rapor is gunu Europe/Istanbul takvim gunudur (UTC+3).
public sealed class IsGunuTests
{
    [Theory]
    [InlineData("2026-12-28T20:59:59Z", "2026-12-28")]
    [InlineData("2026-12-28T21:00:00Z", "2026-12-29")]
    [InlineData("2026-12-29T20:59:59Z", "2026-12-29")]
    public void Turet_GeceYarisi_IstanbulGununuVerir(string an, string beklenen) =>
        Assert.Equal(
            DateOnly.ParseExact(beklenen, "yyyy-MM-dd"),
            IsGunu.Turet(DateTimeOffset.Parse(an, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void Aralik_KapaliGunAraligi_YariAcikAnlaraCevrilir() =>
        Assert.Equal(
            (new DateTimeOffset(2026, 12, 27, 21, 0, 0, TimeSpan.Zero),
             new DateTimeOffset(2026, 12, 29, 21, 0, 0, TimeSpan.Zero)),
            IsGunu.Aralik(new DateOnly(2026, 12, 28), new DateOnly(2026, 12, 29)));

    [Fact]
    public void Aralik_TakviminUclari_TasmadanSinirsizOlur() =>
        Assert.Equal(
            (DateTimeOffset.MinValue, DateTimeOffset.MaxValue),
            IsGunu.Aralik(DateOnly.MinValue, DateOnly.MaxValue));
}
