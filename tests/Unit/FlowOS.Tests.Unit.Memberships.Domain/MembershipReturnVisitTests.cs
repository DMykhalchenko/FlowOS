// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-459 — a visit goes back when the mark it was drawn for is taken off after the close.
public sealed class MembershipReturnVisitTests
{
    private static readonly DateTimeOffset Now = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Day = new(2026, 3, 10);

    private static Membership Studio(int visits = 4, bool unlimited = false) =>
        Membership.Create(TenantId.New(), MembershipClientId.New(), "Базовий", visits,
            new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 3, 31, 0, 0, 0, TimeSpan.Zero), isUnlimited: unlimited);

    [Fact]
    public void ReturnVisit_PutsTheVisitBack_AndTheSameAttendanceCanDrawAgain()
    {
        var membership = Studio();
        var attendance = Guid.NewGuid();
        membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now);

        Assert.True(membership.ReturnVisit(attendance, Now));

        Assert.Equal(4, membership.RemainingVisits);
        Assert.Empty(membership.ConsumedVisits);
        Assert.Equal(4, Assert.Single(membership.DomainEvents.OfType<VisitReturned>()).RemainingVisitsAfter);
        Assert.True(membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now));
        Assert.Equal(3, membership.RemainingVisits);
    }

    [Fact]
    public void ReturnVisit_ForAnAttendanceThatDrewNothing_ChangesNothing()
    {
        var membership = Studio();
        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Day, Now);

        Assert.False(membership.ReturnVisit(Guid.NewGuid(), Now));

        Assert.Equal(3, membership.RemainingVisits);
        Assert.Single(membership.ConsumedVisits);
        Assert.Empty(membership.DomainEvents.OfType<VisitReturned>());
    }

    [Fact]
    public void ReturnVisit_OnAnUnlimitedMembership_DropsTheRecordAndCountsNothing()
    {
        var membership = Studio(visits: 0, unlimited: true);
        var attendance = Guid.NewGuid();
        membership.TryConsumeVisit(attendance, Guid.NewGuid(), Day, Now);
        var remaining = membership.RemainingVisits;

        Assert.True(membership.ReturnVisit(attendance, Now));

        Assert.Equal(remaining, membership.RemainingVisits);
        Assert.Empty(membership.ConsumedVisits);
    }

    [Fact]
    public void ReturnVisit_OnATeachersAbonement_PutsTheVisitBackOnce()
    {
        var teacher = PlatformActorId.New();
        var abonement = TeacherMembershipPlan.Create(teacher, "Пакет", 8, false, 30, 80000, Now).Sell(PlatformActorId.New(), Day, Now);
        var attendance = Guid.NewGuid();
        abonement.TryRedeemVisit(attendance, teacher, Day, Now);

        Assert.True(abonement.ReturnVisit(attendance, Now));
        Assert.False(abonement.ReturnVisit(attendance, Now));

        Assert.Equal(8, abonement.RemainingVisits);
        Assert.Equal(attendance, Assert.Single(abonement.DomainEvents.OfType<TeacherMembershipVisitReturned>()).AttendanceId);
    }
}
