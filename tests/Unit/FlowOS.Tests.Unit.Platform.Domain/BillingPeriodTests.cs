// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// Guards the append-only ordinal-persistence contract (BillingPeriod.cs, DEC-093/#4531): a stored
// subscription's Period is an integer, so a value moving to a different ordinal silently relabels every
// existing row at that period. Also pins the DEC-093 month/months/price table both the purchase path and
// every renewal read from — a divergence here is exactly the #4531 bug (a period priced/renewed wrong).
public sealed class BillingPeriodTests
{
    [Theory]
    [InlineData(BillingPeriod.Month, 0)]
    [InlineData(BillingPeriod.SixMonth, 1)]
    [InlineData(BillingPeriod.Year, 2)]
    public void Period_OrdinalMatchesDec093(BillingPeriod period, int expectedOrdinal)
        => Assert.Equal(expectedOrdinal, (int)period);

    [Theory]
    [InlineData(BillingPeriod.Month, 1)]
    [InlineData(BillingPeriod.SixMonth, 6)]
    [InlineData(BillingPeriod.Year, 12)]
    public void Months_MatchesTheCadence(BillingPeriod period, int expectedMonths)
        => Assert.Equal(expectedMonths, period.Months());

    [Theory]
    [InlineData(BillingPeriod.Month, 500)]
    [InlineData(BillingPeriod.SixMonth, 2700)]
    [InlineData(BillingPeriod.Year, 5000)]
    public void PriceFor_Practitioner_MatchesDec093(BillingPeriod period, decimal expectedUah)
        => Assert.Equal(Money.FromUah(expectedUah), SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Practitioner, period));

    // #4537 (owner decision 2026-08-27) — a Studio subject pays a flat 3x scale of the Practitioner table.
    [Theory]
    [InlineData(BillingPeriod.Month, 1500)]
    [InlineData(BillingPeriod.SixMonth, 8100)]
    [InlineData(BillingPeriod.Year, 15000)]
    public void PriceFor_Studio_Is3xThePractitionerRate(BillingPeriod period, decimal expectedUah)
        => Assert.Equal(Money.FromUah(expectedUah), SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Studio, period));
}
