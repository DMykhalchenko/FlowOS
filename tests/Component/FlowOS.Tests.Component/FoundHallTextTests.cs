using System.Globalization;
using FlowOS.Web.Leasing;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class FoundHallTextTests
{
    private static readonly CultureInfo Uk = CultureInfo.GetCultureInfo("uk-UA");

    [Theory]
    [InlineData(0.6, "600 м")]
    [InlineData(0.604, "600 м")]
    [InlineData(0.0, "10 м")]
    [InlineData(0.999, "1000 м")]
    [InlineData(1.0, "1 км")]
    [InlineData(1.24, "1,2 км")]
    [InlineData(12.0, "12 км")]
    public void Distance_IsMetresUnderAKilometre_AndKilometresFromIt(double km, string expected)
        => Assert.Equal(expected, FoundHallText.Distance(km, "{0} м", "{0} км", Uk));

    [Theory]
    [InlineData(45000, "450 ₴/год")]
    [InlineData(45050, "450,50 ₴/год")]
    [InlineData(0, "0 ₴/год")]
    public void HourPrice_IsWholeHryvniasWhenWhole_AndKopecksOnlyWhenNot(long kopecks, string expected)
        => Assert.Equal(expected, FoundHallText.HourPrice(kopecks, "{0} ₴/год", Uk));

    [Theory]
    [InlineData(90000, "900 ₴")]
    [InlineData(45050, "450,50 ₴")]
    public void Sum_IsWholeHryvniasWhenWhole_WithTheSignAfterIt(long kopecks, string expected)
        => Assert.Equal(expected, FoundHallText.Sum(kopecks, Uk));
}
