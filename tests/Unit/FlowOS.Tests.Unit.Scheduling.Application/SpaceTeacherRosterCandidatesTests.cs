// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #9400 (board NewChat) — the teachers who lead in the space: the roster rows linked to an account, named by the roster's own label.
public sealed class SpaceTeacherRosterCandidatesTests
{
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly TenantId _space = TenantId.New();

    private static StudioInstructor Row(TenantId tenant, string name, PlatformActorId? linked)
    {
        var row = StudioInstructor.Create(tenant, name);
        if (linked is { } actor)
            row.LinkActor(actor);
        return row;
    }

    [Fact]
    public async Task ALinkedRow_IsListedAsATeacher_WithTheRostersName()
    {
        var teacher = PlatformActorId.New();
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, "Марія Бондар", teacher)]);

        var listed = Assert.Single(await new SpaceTeacherRosterCandidates(_instructors).ListAsync(_space, default));

        Assert.Equal(new SpaceWriteCandidate(teacher, SpaceWriteCandidateKind.Teacher, "Марія Бондар"), listed);
    }

    [Fact]
    public async Task AnInstructorWithNoAccount_IsNotListed()
    {
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, "Без акаунта", null)]);

        Assert.Empty(await new SpaceTeacherRosterCandidates(_instructors).ListAsync(_space, default));
    }

    [Fact]
    public async Task TheRosterOfAnotherSpace_IsNotAsked()
    {
        var other = TenantId.New();
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([]);

        Assert.Empty(await new SpaceTeacherRosterCandidates(_instructors).ListAsync(_space, default));
        await _instructors.DidNotReceive().GetByTenantAsync(other, Arg.Any<CancellationToken>());
    }
}
