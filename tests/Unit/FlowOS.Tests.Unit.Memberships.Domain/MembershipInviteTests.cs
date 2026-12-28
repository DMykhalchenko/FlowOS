// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Domain;

// DEC-451 (#13667)
public sealed class MembershipInviteTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    private static MembershipInvite Invite() => MembershipInvite.Create(TenantId.New(), MembershipId.New(), PlatformActorId.New(), GiftCode.New(), Now);

    [Fact]
    public void Accept_IsGoodOnce()
    {
        var invite = Invite();
        var person = PlatformActorId.New();

        invite.Accept(person, Now.AddDays(1));

        Assert.Equal(person, invite.AcceptedBy);
        var again = Assert.Throws<InvalidOperationException>(() => invite.Accept(PlatformActorId.New(), Now.AddDays(1)));
        Assert.Equal("membership.invite_unavailable", again.Message);
    }

    [Theory]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void TheLink_WorksForSevenDays(int daysLater, bool open) => Assert.Equal(open, Invite().IsOpen(Now.AddDays(daysLater)));

    [Fact]
    public void AnAccountMerge_MovesBothSides()
    {
        var invite = Invite();
        var retired = invite.InvitedBy;
        var survivor = PlatformActorId.New();

        invite.MoveActorOnMerge(retired, survivor);

        Assert.Equal(survivor, invite.InvitedBy);
    }
}
