using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IWaitlistRepository
{
    Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task AddAsync(WaitlistEntry entry, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
