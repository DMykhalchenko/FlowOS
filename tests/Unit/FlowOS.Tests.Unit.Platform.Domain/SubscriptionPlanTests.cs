// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// Guards the append-only ordinal-persistence contract (SubscriptionPlan.cs, DEC-088): a stored
// subscription's Plan is an integer, so a value moving to a different ordinal silently relabels every
// existing row of that plan. This pins the three tiers DEC-088 decided to their assigned ordinals —
// a future tier must be added with a NEW value at the end, never by changing one of these.
public sealed class SubscriptionPlanTests
{
    [Theory]
    [InlineData(SubscriptionPlan.Pro, 0)]
    [InlineData(SubscriptionPlan.Starter, 1)]
    [InlineData(SubscriptionPlan.Business, 2)]
    public void Plan_OrdinalMatchesDec088(SubscriptionPlan plan, int expectedOrdinal)
        => Assert.Equal(expectedOrdinal, (int)plan);
}
