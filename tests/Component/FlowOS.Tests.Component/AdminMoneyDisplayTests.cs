using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #5727 — the checkout amount field and payments feed rendered a bare invariant number
// ("1500.50 UAH") instead of money; this is the internal/admin form both now share.
public sealed class AdminMoneyDisplayTests
{
    [Theory]
    [InlineData(150_050, "1 500,50 ₴")]   // grouped thousands, comma decimal, two kopecks kept
    [InlineData(88_800, "888,00 ₴")]           // no trailing-zero dropping — unlike PublicPriceDisplay
    [InlineData(0, "0,00 ₴")]
    [InlineData(1_000_000_00, "1 000 000,00 ₴")] // two group separators
    public void Format_RendersGroupedUkMoney(long kopecks, string expected) =>
        Assert.Equal(expected, AdminMoneyDisplay.Format(kopecks));

    // Deliberately NOT the ambient/current culture — an admin viewing the app in any locale still
    // reads their own studio's money in one shape, exactly as PublicPriceDisplay pins its own separator.
    [Fact]
    public void Format_IsNotAffectedByTheAmbientCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            Assert.Equal("1 500,50 ₴", AdminMoneyDisplay.Format(150_050));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
