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

    // #5505 — the STUDIO's side of the same question GetByActorAsync answers for a practitioner: which
    // people this tenant currently works with. Live (Active|Paused) only and unpaged, unlike
    // GetByTenantAsync: the caller is the instructor roster, which needs every live row to decide which
    // of its own rows may be ended, and a page-20 window would silently omit the rest.
    // #9400 (DEC-397 item 1) — does this practitioner have an ACTIVE collaboration with this studio. Active only: a paused or ended
    // collaboration is not the basis of a chat. A default member so the many test doubles stay valid; only the real repository answers.
    Task<bool> HasActiveAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken)
        => throw new NotSupportedException("HasActiveAsync must be implemented by the real repository.");

    Task<IReadOnlyList<StudioCollaboration>> GetLiveByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

    // #5544 — the requests a PRACTITIONER sent this studio and nobody has answered. Separate from
    // GetLiveByTenantAsync because these rows are Invited, not live, and separate from the invitations
    // the studio itself sent because only these are the studio's to answer (DEC-129). Without this the
    // ruling would strand #4785's find-space flow: the practitioner may no longer accept their own
    // request, and until now no studio surface could see one.
    Task<IReadOnlyList<StudioCollaboration>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);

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
