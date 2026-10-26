using FlowOS.Web.Payments;
using Xunit;

namespace FlowOS.Tests.Component;

// #3391 — the one money format for both public surfaces (the class card and the booking page it links to).
// Asserted directly rather than only through rendered markup: trailing-zero dropping and the invariant
// separator are indistinguishable from a naive ToString() when read off a card's HTML.
public sealed class PublicPriceDisplayTests
{
    [Theory]
    [InlineData(88_800, "888\u00A0₴")]            // whole hryvnias — no ".00" tail
    [InlineData(45_050, "450.5\u00A0₴")]          // one meaningful decimal — the second is dropped
    [InlineData(45_055, "450.55\u00A0₴")]         // two kept
    [InlineData(50, "0.5\u00A0₴")]                // sub-hryvnia
    [InlineData(0, "0\u00A0₴")]                   // the free case never reaches here (the view says «Безкоштовно»)
    [InlineData(100_000, "1\u00A0000\u00A0₴")]    // #8437 — thousands by a non-breaking space, the sign attached to the number
    [InlineData(120_000, "1\u00A0200\u00A0₴")]
    [InlineData(99_999_900, "999\u00A0999\u00A0₴")]
    [InlineData(100_000_000, "1\u00A0000\u00A0000\u00A0₴")]
    [InlineData(120_050, "1\u00A0200.5\u00A0₴")]  // grouping and the decimal tail together
    public void Format_DropsTrailingZeros_GroupsThousands_AndAttachesTheHryvniaSign(long kopecks, string expected) =>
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
            Assert.Equal("450.5\u00A0₴", PublicPriceDisplay.Format(45_050));
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    // #8437 — a break between the number and the sign, or inside a thousands group, would leave «1» and «200 ₴» on two lines.
    [Fact]
    public void Format_ContainsNoBreakableSpace()
    {
        var text = PublicPriceDisplay.Format(1_234_500);

        Assert.DoesNotContain(' ', text);
        Assert.Equal(2, text.Count(c => c == '\u00A0'));
    }
}
