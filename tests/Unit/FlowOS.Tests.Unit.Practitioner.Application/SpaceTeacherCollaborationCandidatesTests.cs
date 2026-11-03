// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #9400 (board NewChat) — the teachers a space works with through an ACTIVE collaboration, named by their practitioner profile; a paused or merely invited one is not listed.
public sealed class SpaceTeacherCollaborationCandidatesTests
{
    private readonly IStudioCollaborationRepository _collaborations = Substitute.For<IStudioCollaborationRepository>();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly TenantId _space = TenantId.New();

    private SpaceTeacherCollaborationCandidates Candidates() => new(_collaborations, _profiles);

    private StudioCollaboration Collaboration(PlatformActorId teacher, bool accepted, bool paused = false)
    {
        var collaboration = StudioCollaboration.Invite(_space, teacher, new PractitionerProfileId(Guid.NewGuid()), CollaborationParty.Studio(_space));
        if (accepted)
            collaboration.Accept(CollaborationParty.Practitioner(teacher));
        if (paused)
            collaboration.Pause(CollaborationParty.Studio(_space));
        return collaboration;
    }

    [Fact]
    public async Task AnActiveCollaboration_ListsTheTeacher_WithTheirProfileName()
    {
        var teacher = PlatformActorId.New();
        _collaborations.GetLiveByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Collaboration(teacher, accepted: true)]);
        _profiles.GetByActorIdsAsync(Arg.Is<IReadOnlyList<PlatformActorId>>(a => a.Count == 1 && a[0] == teacher), Arg.Any<CancellationToken>())
            .Returns([PractitionerProfile.Create(teacher, "Катерина Литвин")]);

        var listed = Assert.Single(await Candidates().ListAsync(_space, default));

        Assert.Equal(new SpaceWriteCandidate(teacher, SpaceWriteCandidateKind.Teacher, "Катерина Литвин"), listed);
    }

    [Fact]
    public async Task APausedOrNotYetAcceptedCollaboration_IsNotListed()
    {
        var paused = PlatformActorId.New();
        var invited = PlatformActorId.New();
        _collaborations.GetLiveByTenantAsync(_space, Arg.Any<CancellationToken>())
            .Returns([Collaboration(paused, accepted: true, paused: true), Collaboration(invited, accepted: false)]);

        Assert.Empty(await Candidates().ListAsync(_space, default));
        await _profiles.DidNotReceive().GetByActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>());
    }
}
