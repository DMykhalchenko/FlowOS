// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// DEC-397 items 2–3 — a LIVE (Active or Paused) collaboration is what keeps a teacher in the team chat; the repository's live read is the source, so a closed one never appears.
public sealed class SpaceTeamCollaborationMembersTests
{
    private readonly IStudioCollaborationRepository _collaborations = Substitute.For<IStudioCollaborationRepository>();
    private readonly TenantId _space = TenantId.New();

    private static StudioCollaboration Collaboration(TenantId space, PlatformActorId practitioner)
        => StudioCollaboration.Invite(space, practitioner, PractitionerProfileId.New(), CollaborationParty.Studio(space));

    [Fact]
    public async Task ThePractitionersOfTheLiveCollaborations_AreTheLeaders_EachOnce()
    {
        var one = PlatformActorId.New();
        var two = PlatformActorId.New();
        _collaborations.GetLiveByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Collaboration(_space, one), Collaboration(_space, one), Collaboration(_space, two)]);

        var leaders = await new SpaceTeamCollaborationMembers(_collaborations).GetLeadersAsync(_space, default);

        Assert.Equal(2, leaders.Count);
        Assert.Contains(one, leaders);
        Assert.Contains(two, leaders);
    }

    [Fact]
    public async Task APersonWithNoLiveCollaboration_IsNotALeader_AndAnotherSpacesIsNotAsked()
    {
        var other = TenantId.New();
        var stranger = PlatformActorId.New();
        _collaborations.GetLiveByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([]);

        Assert.False(await new SpaceTeamCollaborationMembers(_collaborations).IsLeaderAsync(_space, stranger, default));
        await _collaborations.DidNotReceive().GetLiveByTenantAsync(other, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task TheSpacesOfAPerson_AreTheLiveCollaborationsOnly_EachOnce()
    {
        var person = PlatformActorId.New();
        var live = Collaboration(_space, person);
        live.Accept(CollaborationParty.Practitioner(person));
        var closed = Collaboration(TenantId.New(), person);
        closed.Decline(CollaborationParty.Practitioner(person));
        _collaborations.GetByActorAsync(person, Arg.Any<CancellationToken>()).Returns([live, closed]);

        var spaces = await new SpaceTeamCollaborationMembers(_collaborations).GetSpacesOfAsync(person, default);

        Assert.Equal([_space], spaces);
    }
}
