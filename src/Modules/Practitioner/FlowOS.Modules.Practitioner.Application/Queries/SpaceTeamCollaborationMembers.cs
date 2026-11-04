// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

// DEC-397 items 2–3 — the collaboration half of the team chat's membership: every practitioner with a LIVE (Active or Paused) collaboration with the space.
public sealed class SpaceTeamCollaborationMembers : ISpaceTeamMembers
{
    private readonly IStudioCollaborationRepository _collaborations;

    public SpaceTeamCollaborationMembers(IStudioCollaborationRepository collaborations) => _collaborations = collaborations;

    public async Task<bool> IsLeaderAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
        => (await GetLeadersAsync(space, cancellationToken).ConfigureAwait(false)).Contains(person);

    public async Task<IReadOnlyList<PlatformActorId>> GetLeadersAsync(TenantId space, CancellationToken cancellationToken)
    {
        var live = await _collaborations.GetLiveByTenantAsync(space, cancellationToken).ConfigureAwait(false);
        return [.. live.Select(c => c.PractitionerActorId).Distinct()];
    }

    public async Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        var all = await _collaborations.GetByActorAsync(person, cancellationToken).ConfigureAwait(false);
        return [.. all.Where(c => c.Status is CollaborationStatus.Active or CollaborationStatus.Paused).Select(c => c.TenantId).Distinct()];
    }
}
