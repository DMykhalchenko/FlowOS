// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Access;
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
}
