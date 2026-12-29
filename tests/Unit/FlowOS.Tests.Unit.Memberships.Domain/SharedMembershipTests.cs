// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-451 (#13667)
public sealed class SharedMembershipTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 20);
    private static readonly MembershipClientId Owner = MembershipClientId.New();
    private static readonly MembershipClientId Partner = MembershipClientId.New();
    private static readonly MembershipClientId Child = MembershipClientId.New();

    private static Membership Shared(int seats = 3, bool allowsChildren = true) =>
        Membership.Create(TenantId.New(), Owner, "Family", 8, Now, Now.AddDays(30), purchasedAt: Now, seats: seats, allowsChildren: allowsChildren);

    [Fact]
    public void AddMember_AddsThePerson_AndRaisesTheEvent()
    {
        var membership = Shared();

        membership.AddMember(Partner, isChild: false, Now);

        Assert.True(membership.IsUsedBy(Partner));
        Assert.Single(membership.DomainEvents.OfType<MembershipMemberAdded>());
    }

    [Theory]
    [InlineData(1, false, false, "membership.not_shared")]
    [InlineData(2, false, true, "membership.children_not_allowed")]
    public void AddMember_Refuses(int seats, bool allowsChildren, bool isChild, string code)
    {
        var membership = Shared(seats, allowsChildren);

        var error = Assert.Throws<InvalidOperationException>(() => membership.AddMember(Partner, isChild, Now));

        Assert.Equal(code, error.Message);
    }

    // Asked before a child's card is made: it answers as AddMember would and changes nothing.
    [Fact]
    public void EnsureRoomFor_RefusesAsAddMemberWould_AndAddsNobody()
    {
        var full = Shared(seats: 2);
        full.EnsureRoomFor(isChild: true);
        Assert.Empty(full.Members);

        full.AddMember(Partner, isChild: false, Now);

        Assert.Equal("membership.members_full", Assert.Throws<InvalidOperationException>(() => full.EnsureRoomFor(true)).Message);
    }

    [Fact]
    public void AddMember_CountsTheOwnerAsASeat()
    {
        var membership = Shared(seats: 2);
        membership.AddMember(Partner, isChild: false, Now);

        var error = Assert.Throws<InvalidOperationException>(() => membership.AddMember(Child, isChild: true, Now));

        Assert.Equal("membership.members_full", error.Message);
    }

    [Fact]
    public void AddMember_RefusesTheOwnerAndARepeat()
    {
        var membership = Shared();
        membership.AddMember(Partner, isChild: false, Now);

        Assert.Equal("membership.member_exists", Assert.Throws<InvalidOperationException>(() => membership.AddMember(Owner, false, Now)).Message);
        Assert.Equal("membership.member_exists", Assert.Throws<InvalidOperationException>(() => membership.AddMember(Partner, false, Now)).Message);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(51, false)]
    [InlineData(1, true)]
    public void Create_RefusesImpossibleSeats(int seats, bool allowsChildren)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Shared(seats, allowsChildren));

        Assert.Equal("membership.seats_invalid", error.Message);
    }

    [Fact]
    public void EachPersonsAttendance_DrawsOneSharedVisit()
    {
        var membership = Shared();
        membership.AddMember(Partner, isChild: false, Now);

        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Owner);
        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Partner);

        Assert.Equal(6, membership.RemainingVisits);
        Assert.Equal([null, Partner.Value], membership.ConsumedVisits.Select(v => v.MemberClientId));
    }

    // DEC-451 point 3: a pause stops the whole membership, not one person of it.
    [Fact]
    public void APause_StopsTheSharedVisitsForEveryone()
    {
        var membership = Shared();
        membership.AddMember(Partner, isChild: false, Now);
        membership.Suspend("membership.paused", Today, Now);

        foreach (var who in new[] { Owner, Partner })
        {
            Assert.Throws<InvalidOperationException>(() => membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, who));
        }

        Assert.Equal(8, membership.RemainingVisits);
    }

    [Fact]
    public void ARemovedMember_DrawsNoMore_AndKeepsWhatWasDrawn()
    {
        var membership = Shared();
        membership.AddMember(Partner, isChild: false, Now);
        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Partner);

        membership.RemoveMember(Partner, Now);

        var error = Assert.Throws<InvalidOperationException>(
            () => membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Partner));
        Assert.Equal("membership.not_a_member", error.Message);
        Assert.Equal(7, membership.RemainingVisits);
    }

    [Fact]
    public void APersonalMembership_IsDrawnAsBefore_WhateverClientIsNamed()
    {
        var membership = Shared(seats: 1, allowsChildren: false);

        Assert.True(membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Partner));

        Assert.Null(Assert.Single(membership.ConsumedVisits).MemberClientId);
    }

    [Fact]
    public void ReplaceClient_MovesAMemberAndTheirVisits()
    {
        var membership = Shared();
        membership.AddMember(Child, isChild: true, Now);
        membership.TryConsumeVisit(Guid.NewGuid(), Guid.NewGuid(), Today, Now, Child);
        var survivor = MembershipClientId.New();

        membership.ReplaceClient(Child, survivor, Now);

        var member = Assert.Single(membership.Members);
        Assert.Equal(survivor, member.ClientId);
        Assert.True(member.IsChild);
        Assert.Equal(survivor.Value, Assert.Single(membership.ConsumedVisits).MemberClientId);
        Assert.Equal(Owner, membership.ClientId);
    }

    [Fact]
    public void ReplaceClient_OfTheOwnerByAMember_LeavesOneSeat()
    {
        var membership = Shared();
        membership.AddMember(Partner, isChild: false, Now);

        membership.ReplaceClient(Owner, Partner, Now);

        Assert.Equal(Partner, membership.ClientId);
        Assert.Empty(membership.Members);
    }
}
