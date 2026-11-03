// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// DEC-397 items 2–3 — the roster half of the team chat's membership: every instructor of the space's own roster that is linked to an account. A row with no linked account is never a member.
public sealed class SpaceTeamRosterMembers : ISpaceTeamMembers
{
    private readonly IStudioInstructorRepository _instructors;

    public SpaceTeamRosterMembers(IStudioInstructorRepository instructors) => _instructors = instructors;

    public async Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
        => (await GetLeadersAsync(space, cancellationToken).ConfigureAwait(false)).Contains(person);

    public async Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken)
    {
        var roster = await _instructors.GetByTenantAsync(space, cancellationToken).ConfigureAwait(false);
        return [.. roster.Where(i => i.LinkedActorId.HasValue).Select(i => i.LinkedActorId!.Value).Distinct()];
    }

    public async Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var rows = await _instructors.GetByLinkedActorIdsAsync([person], cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(i => i.TenantId).Distinct()];
    }
}
