// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #9400 (DEC-397 item 1) — the collaboration half of the teacher basis asks only the studio's own Active collaboration.
public sealed class SpaceTeacherCollaborationBasisTests
{
    private readonly IStudioCollaborationRepository _collaborations = Substitute.For<IStudioCollaborationRepository>();
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    [Fact]
    public async Task AnActiveCollaboration_IsTheBasis()
    {
        _collaborations.HasActiveAsync(_space, _teacher, Arg.Any<CancellationToken>()).Returns(true);

        Assert.True(await new SpaceTeacherCollaborationBasis(_collaborations).WorksWithSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task NoActiveCollaboration_IsNoBasis()
    {
        _collaborations.HasActiveAsync(_space, _teacher, Arg.Any<CancellationToken>()).Returns(false);

        Assert.False(await new SpaceTeacherCollaborationBasis(_collaborations).WorksWithSpaceAsync(_space, _teacher, default));
    }

    [Fact]
    public async Task AnotherSpacesCollaboration_IsNotThisSpacesBasis()
    {
        var other = TenantId.New();
        _collaborations.HasActiveAsync(other, _teacher, Arg.Any<CancellationToken>()).Returns(true);

        Assert.False(await new SpaceTeacherCollaborationBasis(_collaborations).WorksWithSpaceAsync(_space, _teacher, default));
    }
}
