// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IStudioCollaborationRepository
{
    Task<StudioCollaboration?> FindAsync(CollaborationId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudioCollaboration>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudioCollaboration>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #3888 — the practitioner-side half of the catalog's location filter: given the listable tenants
    // for a chosen locality (resolved by the Web layer via IPublicStudioDirectoryClient), which profiles
    // have an ACTIVE collaboration with any of them. Active only — an Invited or Ended collaboration
    // does not make a practitioner findable under that studio's location, matching SearchAsync's own
    // Status == Active gate on the profile side.
    Task<IReadOnlyList<PractitionerProfileId>> GetActiveProfileIdsByTenantsAsync(
        IReadOnlyList<TenantId> tenantIds, CancellationToken cancellationToken);

    Task AddAsync(StudioCollaboration collaboration, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
