// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// Pins SubscriptionTierRank's own table. The ranking it encodes came from DEC-088's three-tier ladder
// (Старт 500 < Розвиток/Pro 2500 < Бізнес 5000), which DEC-093 superseded — FlowOS sells ONE paid
// subscription, and SubscriptionTierRank has zero production call sites. These tests therefore guard a
// DEAD mechanism, deliberately: they exist so that if the ladder is ever revived, the invariant it was
// built on is still enforced — SubscriptionPlan's ordinal is introduction order, NOT price rank, so
// collapsing this to `(int)plan` would silently reorder the tiers.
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
