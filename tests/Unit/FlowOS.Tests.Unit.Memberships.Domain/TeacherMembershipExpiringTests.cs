// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #12916 — a teacher's membership answers «закінчується» and «строк минув» with the same rule as a space's.
public sealed class TeacherMembershipExpiringTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly First = new(2099, 1, 1);

    private static TeacherMembership Sold(int visits, int days) =>
        TeacherMembershipPlan.Create(PlatformActorId.New(), "Пакет", visits, false, days, 80000, Now).Sell(PlatformActorId.New(), First, Now);

    [Fact]
    public void ItIsExpiring_InItsLastWeek_AndNotBefore()
    {
        var membership = Sold(visits: 4, days: 30);
        var lastDay = DateOnly.FromDateTime(membership.ValidUntil.UtcDateTime);

        Assert.False(membership.IsExpiringOn(lastDay.AddDays(-Membership.ExpiringDaysThreshold - 1)));
        Assert.True(membership.IsExpiringOn(lastDay.AddDays(-Membership.ExpiringDaysThreshold)));
        Assert.False(membership.HasLapsedOn(lastDay));
        Assert.True(membership.HasLapsedOn(lastDay.AddDays(1)));
        Assert.False(membership.IsExpiringOn(lastDay.AddDays(1)));
    }

    [Fact]
    public void ItIsExpiring_OnItsLastVisit() => Assert.True(Sold(visits: 1, days: 30).IsExpiringOn(First));
}
