using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #3391 — the one money format for both public surfaces (the class card and the booking page it links to).
// Asserted directly rather than only through rendered markup: trailing-zero dropping and the invariant
// separator are indistinguishable from a naive ToString() when read off a card's HTML.
public sealed class PublicPriceDisplayTests
{
    [Theory]
    [InlineData(88_800, "888 ₴")]            // whole hryvnias — no ".00" tail
    [InlineData(45_050, "450.5 ₴")]          // one meaningful decimal — the second is dropped
    [InlineData(45_055, "450.55 ₴")]         // two kept
    [InlineData(50, "0.5 ₴")]                // sub-hryvnia
    [InlineData(0, "0 ₴")]                   // the free case never reaches here (the view says «Безкоштовно»)
    public void Format_DropsTrailingZeros_AndSuffixesTheHryvniaSign(long kopecks, string expected) =>
        Assert.Equal(expected, PublicPriceDisplay.Format(kopecks));

    // The invariant decimal separator is inherited from BookingPage, not chosen — pinned so a well-meant
    // "localize this" change has to face the fact that it moves the booking page's price too.
    [Fact]
    public void Format_UsesTheInvariantSeparator_WhateverTheAmbientCulture()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("uk-UA");
            Assert.Equal("450.5 ₴", PublicPriceDisplay.Format(45_050));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }
}
