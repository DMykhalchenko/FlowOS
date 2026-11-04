// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// DEC-397 items 2–3 — the roster half of the team chat's membership: only an instructor linked to an account is ever a member.
public sealed class SpaceTeamRosterMembersTests
{
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly TenantId _space = TenantId.New();

    private static StudioInstructor Row(TenantId tenant, PlatformActorId? linked)
    {
        var row = StudioInstructor.Create(tenant, "Марія Бондар");
        if (linked is { } actor)
            row.LinkActor(actor);
        return row;
    }

    [Fact]
    public async Task OnlyLinkedRows_AreLeaders_AnInstructorWithNoAccountIsNever()
    {
        var teacher = PlatformActorId.New();
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, teacher), Row(_space, null)]);

        var members = new SpaceTeamRosterMembers(_instructors);

        Assert.Equal([teacher], await members.GetLeadersAsync(_space, default));
        Assert.True(await members.IsLeaderAsync(_space, teacher, default));
        Assert.False(await members.IsLeaderAsync(_space, PlatformActorId.New(), default));
    }

    [Fact]
    public async Task TheSpacesOfAPerson_AreThoseWhoseRosterLinksThem_EachOnce()
    {
        var teacher = PlatformActorId.New();
        _instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns([Row(_space, teacher), Row(_space, teacher)]);

        Assert.Equal([_space], await new SpaceTeamRosterMembers(_instructors).GetSpacesOfAsync(teacher, default));
    }
}
