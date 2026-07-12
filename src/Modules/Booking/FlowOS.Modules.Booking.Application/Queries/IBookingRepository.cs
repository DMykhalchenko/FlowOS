using FlowOS.BuildingBlocks.Domain.Tenancy;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

public interface IBookingRepository
{
    Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken);
    // The «Бронювання» cell's window (#2536): every booking of the tenant REQUESTED in [from, to], any
    // status. Status marks the row (and decides whether it can still be cancelled); it does not select
    // which rows exist.
    Task<IReadOnlyList<BookingAggregate>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);

    // Cross-tenant by design (#2017) — a student's own bookings span studios; the relationship
    // graph is platform-scoped (mirrors GetStudentFeedQuery, DEC-031/033). Self-service only:
    // scoped by the caller's own ClientId, never used for cross-tenant listing of OTHER clients.
    Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(ClientId clientId, CancellationToken cancellationToken);
    Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken);
    Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken);
    Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
