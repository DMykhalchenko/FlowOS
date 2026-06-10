using FlowOS.BuildingBlocks.Domain.Monetary;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class MoneyTests
{
    [Theory]
    [InlineData(12345, "123.45 UAH")]
    [InlineData(10000, "100.00 UAH")]
    [InlineData(0, "0.00 UAH")]
    [InlineData(5, "0.05 UAH")]
    public void ToDisplay_FormatsKopecksAsUah(long kopecks, string expected)
    {
        Assert.Equal(expected, Money.FromKopecks(kopecks).ToDisplay());
    }

    [Fact]
    public void ToString_MatchesToDisplay()
    {
        var money = Money.FromKopecks(12345);
        Assert.Equal(money.ToDisplay(), money.ToString());
    }

    [Theory]
    [InlineData(123.45, 12345)]
    [InlineData(100, 10000)]
    [InlineData(0.05, 5)]
    public void FromUah_ConvertsToKopecks(decimal uah, long expectedKopecks)
    {
        Assert.Equal(expectedKopecks, Money.FromUah(uah).Kopecks);
    }

    [Fact]
    public void FromUah_RoundsHalfKopeckAwayFromZero()
    {
        Assert.Equal(101, Money.FromUah(1.005m).Kopecks);
    }

    [Fact]
    public void Uah_ReturnsMajorUnits()
    {
        Assert.Equal(123.45m, Money.FromKopecks(12345).Uah);
    }

    [Fact]
    public void FromKopecks_RoundTripsThroughUah()
    {
        Assert.Equal(12345, Money.FromUah(Money.FromKopecks(12345).Uah).Kopecks);
    }
}
