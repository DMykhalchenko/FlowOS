// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #9400 (DEC-397 item 1) — the leading half of the teacher basis: the space's own roster holds a row linked to the teacher's account.
public sealed class SpaceTeacherLeadsBasisTests
{
    private readonly IStudioInstructorRepository _instructors = Substitute.For<IStudioInstructorRepository>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    private SpaceTeacherLeadsBasis Basis() => new(_instructors);

    private StudioInstructor Row(TenantId tenant, PlatformActorId? linked)
    {
        var row = StudioInstructor.Create(tenant, "Марія Бондар");
        if (linked is { } actor)
            row.LinkActor(actor);
        return row;
    }

    [Fact]
    public async Task ALinkedRowOnTheSpacesRoster_IsTheBasis()
    {
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, _teacher)]);

        Assert.True(await Basis().WorksWithSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task AnInstructorWithNoAccount_IsNeverAParty()
    {
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, null)]);

        Assert.False(await Basis().WorksWithSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task AnotherPersonsLinkedRow_IsNotThisTeachers()
    {
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([Row(_space, PlatformActorId.New())]);

        Assert.False(await Basis().WorksWithSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task TheRosterOfAnotherSpace_IsNotAsked()
    {
        var other = TenantId.New();
        _instructors.GetByTenantAsync(other, Arg.Any<CancellationToken>()).Returns([Row(other, _teacher)]);
        _instructors.GetByTenantAsync(_space, Arg.Any<CancellationToken>()).Returns([]);

        Assert.False(await Basis().WorksWithSpaceAsync(_space, _teacher, default));
        await _instructors.DidNotReceive().GetByTenantAsync(other, Arg.Any<CancellationToken>());
    }
}
