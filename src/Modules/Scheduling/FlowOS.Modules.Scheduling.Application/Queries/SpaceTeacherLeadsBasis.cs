// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #9400 (DEC-397 item 1) — the other half of the teacher basis: the teacher leads in the space, i.e. the space's instructor roster holds a row
// linked to their account. A row with no linked account (an instructor without an account) is never a party (D24-I3), so it answers false.
public sealed class SpaceTeacherLeadsBasis : ISpaceTeacherWriteBasis
{
    private readonly IStudioInstructorRepository _instructors;

    public SpaceTeacherLeadsBasis(IStudioInstructorRepository instructors) => _instructors = instructors;

    public async Task<bool> WorksWithSpaceAsync(TenantId space, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        var roster = await _instructors.GetByTenantAsync(space, cancellationToken).ConfigureAwait(false);
        return roster.Any(i => i.LinkedActorId == teacher);
    }
}
