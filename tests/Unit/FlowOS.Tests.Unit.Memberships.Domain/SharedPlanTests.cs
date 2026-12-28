// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-451 (#13667) — the settings of a shared plan and what carries them to the membership.
public sealed class SharedPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 20);

    private static MembershipPlan Plan(int seats = 4, bool allowsChildren = true) =>
        MembershipPlan.Create(TenantId.New(), "Family", 8, false, 60, 160_000, seats: seats, allowsChildren: allowsChildren);

    [Fact]
    public void APurchase_CopiesTheSharing_AndALaterEditDoesNotReachIt()
    {
        var plan = Plan();
        var purchase = MembershipPurchase.Request(plan, MembershipClientId.New(), Now);

        plan.SetSharing(1, false, Now);
        var membership = purchase.CreateMembership(purchase.ClientId, Today, Now);

        Assert.Equal(4, membership.Seats);
        Assert.True(membership.AllowsChildren);
    }

    [Fact]
    public void APersonalPlan_GivesAPersonalMembership()
    {
        var purchase = MembershipPurchase.Request(Plan(seats: 1, allowsChildren: false), MembershipClientId.New(), Now);

        Assert.False(purchase.CreateMembership(purchase.ClientId, Today, Now).IsShared);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(51, false)]
    [InlineData(1, true)]
    public void ImpossibleSharing_IsRefused_OnCreateAndOnChange(int seats, bool allowsChildren)
    {
        var plan = Plan();

        Assert.Equal("membership.seats_invalid", Assert.Throws<InvalidOperationException>(() => Plan(seats, allowsChildren)).Message);
        Assert.Equal("membership.seats_invalid", Assert.Throws<InvalidOperationException>(() => plan.SetSharing(seats, allowsChildren, Now)).Message);
        Assert.Equal(4, plan.Seats);
    }

    [Fact]
    public void AMemberMergedIntoTheOwner_LeavesOwnerVisits()
    {
        var owner = MembershipClientId.New();
        var member = MembershipClientId.New();
        var membership = Membership.Create(TenantId.New(), owner, "Family", 8, Now, Now.AddDays(30), purchasedAt: Now, seats: 2);
        membership.AddMember(member, isChild: false, Now);
        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, member);

        membership.ReplaceClient(member, owner, Now);

        Assert.Null(Assert.Single(membership.ConsumedVisits).MemberClientId);
        Assert.Empty(membership.Members);
    }
}
