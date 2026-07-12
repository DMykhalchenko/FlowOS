using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IWaitlistRepository
{
    Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);

    // The «Черга» cell's window (#2517): every waitlist entry joined in [from, to], ANY status, across all
    // clients and all slots. Nothing here answered "who is waiting, and for what?" before — you could find
    // ONE entry if you already knew both the client and the slot, or the queue for a slot you had already
    // chosen. Status must not be filtered: it is what places the row on the cell's axis.
    Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task AddAsync(WaitlistEntry entry, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
