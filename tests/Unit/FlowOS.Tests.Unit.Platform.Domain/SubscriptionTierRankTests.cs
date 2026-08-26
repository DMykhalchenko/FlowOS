// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// SubscriptionPlan's ordinal is introduction order (Pro=0, Starter=1, Business=2), NOT price rank
// (Старт 500 < Розвиток/Pro 2500 < Бізнес 5000, per DEC-088). These tests would fail if
// SubscriptionTierRank ever collapsed to reading `(int)plan` directly instead of its own table.
public sealed class SubscriptionTierRankTests
{
    [Fact]
    public void StarterRanksBelowPro_DespiteLowerOrdinalOnPro()
        => Assert.False(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Starter, SubscriptionPlan.Pro));

    [Fact]
    public void ProRanksAboveStarter()
        => Assert.True(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Pro, SubscriptionPlan.Starter));

    [Fact]
    public void BusinessRanksAboveEveryOtherTier()
    {
        Assert.True(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Business, SubscriptionPlan.Starter));
        Assert.True(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Business, SubscriptionPlan.Pro));
    }

    [Fact]
    public void StarterAndProDoNotRankAboveBusiness()
    {
        Assert.False(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Starter, SubscriptionPlan.Business));
        Assert.False(SubscriptionTierRank.IsAtLeast(SubscriptionPlan.Pro, SubscriptionPlan.Business));
    }

    [Theory]
    [InlineData(SubscriptionPlan.Pro)]
    [InlineData(SubscriptionPlan.Starter)]
    [InlineData(SubscriptionPlan.Business)]
    public void EveryTierIsAtLeastItself(SubscriptionPlan plan)
        => Assert.True(SubscriptionTierRank.IsAtLeast(plan, plan));

    [Theory]
    [InlineData(SubscriptionPlan.Starter, 1)]
    [InlineData(SubscriptionPlan.Pro, 2)]
    [InlineData(SubscriptionPlan.Business, 3)]
    public void RankOrder_IsPriceOrder_NotOrdinal(SubscriptionPlan plan, int expectedRank)
        => Assert.Equal(expectedRank, SubscriptionTierRank.Of(plan));
}
