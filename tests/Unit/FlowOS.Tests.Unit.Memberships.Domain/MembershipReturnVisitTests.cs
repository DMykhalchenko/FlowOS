// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// #14053 — «came» is taken off a closed class: the visit drawn for that attendance goes back to the abonement.
public sealed class MembershipReturnVisitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 2, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 11, 2);

    private static Membership Issue(int visits, bool unlimited = false) =>
        Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", visits, Now.AddDays(-1), Now.AddDays(30), isUnlimited: unlimited);

    [Fact]
    public void ReturnVisit_GivesTheVisitBackOnce_AndTheAttendanceCanBeDrawnAgain()
    {
        var membership = Issue(4);
        var attendance = Guid.NewGuid();
        membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now);

        Assert.True(membership.ReturnVisit(attendance, Now));
        Assert.False(membership.ReturnVisit(attendance, Now));

        Assert.Equal(4, membership.RemainingVisits);
        Assert.Equal(4, Assert.Single(membership.DomainEvents.OfType<VisitReturned>()).RemainingVisitsAfter);
        Assert.True(membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now));
    }

    [Fact]
    public void ReturnVisit_OfAnAttendanceNeverDrawn_ChangesNothing()
    {
        var membership = Issue(4);

        Assert.False(membership.ReturnVisit(Guid.NewGuid(), Now));
        Assert.Equal(4, membership.RemainingVisits);
        Assert.Empty(membership.DomainEvents.OfType<VisitReturned>());
    }

    [Fact]
    public void ReturnVisit_OnAnUnlimitedMembership_ForgetsTheVisitAndCountsNothing()
    {
        var membership = Issue(0, unlimited: true);
        var attendance = Guid.NewGuid();
        membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now);

        Assert.True(membership.ReturnVisit(attendance, Now));
        Assert.Equal(0, membership.RemainingVisits);
        Assert.Empty(membership.ConsumedVisits);
    }
}
