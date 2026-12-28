// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Memberships.Application;

// DEC-451 (#13667) — who may add and remove a member of a shared membership.
public sealed class MembershipMemberCommandTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    private readonly TenantId _space = TenantId.New();
    private readonly MembershipClientId _owner = MembershipClientId.New();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private Membership Shared()
    {
        var membership = Membership.Create(_space, _owner, "Family", 8, Now.AddDays(-1), Now.AddDays(30), seats: 3);
        _memberships.FindAsync(membership.Id, _space, Arg.Any<CancellationToken>()).Returns(membership);
        return membership;
    }

    private Task Remove(Membership membership, MembershipClientId member, MembershipClientId? by) =>
        new RemoveMembershipMemberHandler(_memberships, new Clock())
            .HandleAsync(new RemoveMembershipMemberCommand(_space, membership.Id, member, by), CancellationToken.None);

    [Fact]
    public async Task TheSpaceAddsItsClient_AndRemovesThem()
    {
        var membership = Shared();
        var member = MembershipClientId.New();

        await new AddMembershipMemberHandler(_memberships, new Clock())
            .HandleAsync(new AddMembershipMemberCommand(_space, membership.Id, member), CancellationToken.None);

        Assert.Equal(member, Assert.Single(membership.Members).ClientId);
        _memberships.Received(1).TouchForConcurrency(membership);

        await Remove(membership, member, by: null);

        Assert.Empty(membership.Members);
    }

    [Fact]
    public async Task AnotherMember_MayNotRemove()
    {
        var membership = Shared();
        var member = MembershipClientId.New();
        membership.AddMember(member, isChild: false, Now);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Remove(membership, member, MembershipClientId.New()));

        Assert.Single(membership.Members);
    }

    [Fact]
    public async Task AMembershipOfAnotherSpace_IsNotFound()
    {
        var add = new AddMembershipMemberHandler(_memberships, new Clock());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            add.HandleAsync(new AddMembershipMemberCommand(TenantId.New(), MembershipId.New(), MembershipClientId.New()), CancellationToken.None));

        Assert.Equal("membership.not_found", error.Message);
    }
}
