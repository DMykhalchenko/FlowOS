// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Domain;

// #7424 (DEC-250 D21-K2) — the first-class price under a slot's offer: Free is nothing, Percent(n) is the full price × (1 − n%) to the kopeck.
public sealed class TrialOfferPriceTests
{
    [Fact]
    public void Free_CostsNothing() =>
        Assert.Equal(0, TrialOffer.Free.PriceFor(50_000));

    [Theory]
    [InlineData(50_000, 50, 25_000)]
    [InlineData(50_000, 1, 49_500)]
    [InlineData(50_000, 99, 500)]
    [InlineData(33_333, 30, 23_333)] // 23 333.1 rounds down
    [InlineData(33_335, 30, 23_335)] // 23 334.5 rounds away from zero
    [InlineData(1, 50, 1)]           // 0.5 kopeck rounds up, never to a free class by rounding alone
    [InlineData(1, 99, 0)]           // 0.01 kopeck
    [InlineData(0, 40, 0)]
    public void Percent_ChargesTheRestOfTheFullPrice_RoundedToTheKopeck(long fullPrice, byte percent, long expected) =>
        Assert.Equal(expected, TrialOffer.OfPercent(percent).PriceFor(fullPrice));

    [Fact]
    public void None_HasNoTrialPrice()
    {
        var error = Assert.Throws<InvalidOperationException>(() => TrialOffer.None.PriceFor(50_000));
        Assert.Equal("schedule.trial_offer_none_has_no_price", error.Message);
    }

    [Fact]
    public void ANegativeFullPrice_IsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => TrialOffer.OfPercent(10).PriceFor(-1));
        Assert.Equal("schedule.trial_price_negative", error.Message);
    }
}
