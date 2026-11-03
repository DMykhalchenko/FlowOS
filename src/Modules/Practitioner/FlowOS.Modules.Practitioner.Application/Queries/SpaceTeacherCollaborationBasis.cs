// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// #9400 (DEC-397 item 1) — one half of the teacher basis: the teacher has an ACTIVE collaboration with the space. Practitioner owns that fact;
// Conversations asks it through the kernel contract and references nothing here.
public sealed class SpaceTeacherCollaborationBasis : ISpaceTeacherWriteBasis
{
    private readonly IStudioCollaborationRepository _collaborations;

    public SpaceTeacherCollaborationBasis(IStudioCollaborationRepository collaborations) => _collaborations = collaborations;

    public Task<bool> WorksWithSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken)
        => _collaborations.HasActiveAsync(space, teacher, cancellationToken);
}
