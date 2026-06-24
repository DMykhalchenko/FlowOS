using FlowOS.BuildingBlocks.Domain.Tenancy;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IBookingRepository
{
    Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);
    Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);
    Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
