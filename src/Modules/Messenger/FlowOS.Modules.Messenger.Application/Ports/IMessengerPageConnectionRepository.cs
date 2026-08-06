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

    Task AddAsync(MessengerPageConnection connection, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
