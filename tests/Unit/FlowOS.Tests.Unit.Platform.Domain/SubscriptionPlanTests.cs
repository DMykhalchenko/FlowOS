// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

// Guards the append-only ordinal-persistence contract (SubscriptionPlan.cs): a stored subscription's
// Plan is an integer, so a value moving to a different ordinal silently relabels every existing row of
// that plan. This pins each existing value to its assigned ordinal — a future plan must be added with a
// NEW value at the end, never by changing one of these.
//
// Only `Pro` is sold. `Starter`/`Business` are DEC-088 residue that DEC-093 superseded and were never
// sold to anyone; they are pinned here for the same reason they are not deleted — the ordinal is
// persisted, so removing or renumbering them is the hazard this file exists to prevent.
public sealed class SubscriptionPlanTests
{
    [Theory]
    [InlineData(SubscriptionPlan.Pro, 0)]
    [InlineData(SubscriptionPlan.Starter, 1)]
    [InlineData(SubscriptionPlan.Business, 2)]
    public void Plan_OrdinalMatchesDec088(SubscriptionPlan plan, int expectedOrdinal)
        => Assert.Equal(expectedOrdinal, (int)plan);
}
