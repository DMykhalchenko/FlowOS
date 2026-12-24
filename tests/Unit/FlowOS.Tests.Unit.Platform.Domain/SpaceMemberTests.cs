// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Events;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Domain;

public sealed class SpaceMemberTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 13, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CreateOwner_IsActiveAtOnce_AndHasNoInviter()
    {
        var owner = SpaceMember.CreateOwner(TenantId.New(), new PlatformActorId(Guid.NewGuid()), Now);

        Assert.Equal(SpaceRole.Owner, owner.Role);
        Assert.True(owner.GrantsAccess);
        Assert.Null(owner.InvitedBy);
        Assert.Equal(Now, owner.JoinedAtUtc);
    }

    [Fact]
    public void InviteAdministrator_GrantsNothingUntilAccepted()
    {
        var owner = new PlatformActorId(Guid.NewGuid());
        var invited = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), owner, Now);

        Assert.Equal(SpaceRole.Administrator, invited.Role);
        Assert.False(invited.GrantsAccess);
        Assert.Equal(owner, invited.InvitedBy);
        Assert.Null(invited.JoinedAtUtc);
    }

    [Fact]
    public void Accept_OpensAccess_AndIsIdempotent()
    {
        var invited = SpaceMember.InviteAdministrator(
            TenantId.New(), new PlatformActorId(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), Now);

        invited.Accept(Now);
        invited.Accept(Now.AddDays(1));

        Assert.True(invited.GrantsAccess);
        Assert.Equal(Now, invited.JoinedAtUtc);
    }

    [Fact]
    public void InviteAdministrator_RefusesAnInvitationOfOneself()
    {
        var self = new PlatformActorId(Guid.NewGuid());

        var error = Assert.Throws<InvalidOperationException>(() => SpaceMember.InviteAdministrator(TenantId.New(), self, self, Now));

        Assert.Equal("space_member.cannot_invite_self", error.Message);
    }

    [Fact]
    public void TheOwner_CannotBeRemoved_AnAdministratorCan()
    {
        var owner = SpaceMember.CreateOwner(TenantId.New(), new PlatformActorId(Guid.NewGuid()), Now);
        var admin = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), Now);

        var error = Assert.Throws<InvalidOperationException>(owner.EnsureRemovable);
        admin.EnsureRemovable();

        Assert.Equal("space_member.owner_cannot_be_removed", error.Message);
    }

    [Fact]
    public void InvitingAnAdministrator_RaisesTheInvitationOnce_WithBothPeople()
    {
        var space = TenantId.New();
        var invitee = new PlatformActorId(Guid.NewGuid());
        var owner = new PlatformActorId(Guid.NewGuid());

        var invited = SpaceMember.InviteAdministrator(space, invitee, owner, Now);

        var raised = Assert.IsType<SpaceAdministratorInvited>(Assert.Single(invited.DomainEvents));
        Assert.Equal((space, invitee, owner, invited.Id), (raised.Space, raised.Invitee, raised.InvitedBy, raised.MemberId));
    }

    [Fact]
    public void Accepting_RaisesTheAcceptanceOnce_AndAnOwnerRowRaisesNothing()
    {
        var invited = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), Now);
        invited.ClearDomainEvents();

        invited.Accept(Now);
        invited.Accept(Now.AddDays(1));

        Assert.IsType<SpaceInvitationAccepted>(Assert.Single(invited.DomainEvents));
        Assert.Empty(SpaceMember.CreateOwner(TenantId.New(), new PlatformActorId(Guid.NewGuid()), Now).DomainEvents);
    }

    [Fact]
    public void Withdrawing_RaisesTheWithdrawalForAWaitingInvitation_AndNothingForAnAcceptedAdministrator()
    {
        var waiting = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), Now);
        var accepted = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), new PlatformActorId(Guid.NewGuid()), Now);
        accepted.Accept(Now);
        waiting.ClearDomainEvents();
        accepted.ClearDomainEvents();

        waiting.Withdraw(Now);
        accepted.Withdraw(Now);

        Assert.IsType<SpaceInvitationWithdrawn>(Assert.Single(waiting.DomainEvents));
        Assert.Empty(accepted.DomainEvents);
    }

    private static SpaceMember Administrator(PlatformActorId owner)
    {
        var member = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), owner, Now);
        member.Accept(Now);
        member.ClearDomainEvents();
        return member;
    }

    [Fact]
    public void Ownership_IsOffered_ThenTaken_AndOnlyThenTheRoleChanges()
    {
        var owner = new PlatformActorId(Guid.NewGuid());
        var member = Administrator(owner);

        member.OfferOwnership(owner, Now);
        member.OfferOwnership(owner, Now);

        Assert.Equal(SpaceRole.Administrator, member.Role);
        Assert.IsType<SpaceOwnershipOffered>(Assert.Single(member.DomainEvents));

        member.TakeOwnership(owner, Now);

        Assert.Equal(SpaceRole.Owner, member.Role);
        Assert.Null(member.OwnershipOfferedAtUtc);
        Assert.IsType<SpaceOwnershipTransferred>(member.DomainEvents.Last());
    }

    [Fact]
    public void Ownership_IsNotOfferedToAPersonWhoHasNotAccepted()
    {
        var owner = new PlatformActorId(Guid.NewGuid());
        var waiting = SpaceMember.InviteAdministrator(TenantId.New(), new PlatformActorId(Guid.NewGuid()), owner, Now);

        var error = Assert.Throws<InvalidOperationException>(() => waiting.OfferOwnership(owner, Now));

        Assert.Equal("space_member.ownership_needs_administrator", error.Message);
    }

    [Fact]
    public void AWithdrawnOrDeclinedOffer_CannotBeTaken()
    {
        var owner = new PlatformActorId(Guid.NewGuid());
        var withdrawn = Administrator(owner);
        withdrawn.OfferOwnership(owner, Now);
        withdrawn.WithdrawOwnershipOffer(Now);
        var declined = Administrator(owner);
        declined.OfferOwnership(owner, Now);
        declined.DeclineOwnership(Now);

        foreach (var member in new[] { withdrawn, declined })
            Assert.Equal("space_member.ownership_not_offered", Assert.Throws<InvalidOperationException>(() => member.TakeOwnership(owner, Now)).Message);

        Assert.IsType<SpaceOwnershipOfferWithdrawn>(withdrawn.DomainEvents.Last());
        Assert.IsType<SpaceOwnershipOfferDeclined>(declined.DomainEvents.Last());
    }
}
