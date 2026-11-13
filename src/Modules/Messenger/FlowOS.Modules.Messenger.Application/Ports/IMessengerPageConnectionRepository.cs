// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Modules.Messenger.Application.Ports;

public interface IMessengerPageConnectionRepository
{
    Task<MessengerPageConnection?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken);

    // The lookup the dispatcher performs: is there a live connection for this tenant+surface at all,
    // regardless of which specific page. Honest failure (messenger.page_not_connected) depends on this.
    Task<MessengerPageConnection?> FindConnectedByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken);

    // Meta v2 L2 (#10243) — EVERY live connection of a tenant+surface: the one-live-Page rule has to retire all the others, and data from
    // the per-surface connect can hold more than one.
    Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(
        TenantId tenantId, MessengerSurface surface, CancellationToken cancellationToken);

    // The ONE deliberate cross-tenant lookup (#3858): the inbound webhook knows only the Meta Page/IG
    // account id from the payload, not the tenant — TenantId is what this resolves, exactly the
    // "leadgen_id → form_id → owner lookup" shape meta-social-blueprint.md's DEC-065 pattern already
    // uses. Every query after this one is tenant-scoped as usual; this is where tenant BECOMES known,
    // not a place that skips scoping it.
    Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(
        MetaPageId pageId, MessengerSurface surface, CancellationToken cancellationToken);

    Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
