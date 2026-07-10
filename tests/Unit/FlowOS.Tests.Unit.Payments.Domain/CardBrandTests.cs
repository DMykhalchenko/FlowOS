using FlowOS.Modules.Payments.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Payments.Domain;

// #2371 — the single shared card-brand resolver both provider callbacks now use (was two divergent,
// in-isolation-untestable private methods). FromBin is monobank's BIN heuristic; FromProviderName is
// LiqPay's own brand token.
public sealed class CardBrandTests
{
    [Theory]
    [InlineData('4', "Visa")]
    [InlineData('5', "Mastercard")]
    [InlineData('3', "Unknown")]
    [InlineData('2', "Unknown")]
    [InlineData('6', "Unknown")]
    public void FromBin_MapsLeadingDigitToScheme(char binDigit, string expected)
        => Assert.Equal(expected, CardBrand.FromBin(binDigit));

    [Theory]
    [InlineData("visa", "Visa")]
    [InlineData("mc", "Mastercard")]
    [InlineData("mastercard", "Mastercard")]
    [InlineData("VISA", "Visa")]
    [InlineData("  visa  ", "Visa")]
    [InlineData("amex", "Unknown")]
    [InlineData("", "Unknown")]
    [InlineData(null, "Unknown")]
    public void FromProviderName_MapsProviderTokenToScheme_TrimmedAndCaseInsensitive(string? providerBrand, string expected)
        => Assert.Equal(expected, CardBrand.FromProviderName(providerBrand));
}
