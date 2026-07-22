using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class BookingRepository : IBookingRepository
{
    private readonly BookingDbContext _db;

    public BookingRepository(BookingDbContext db) => _db = db;

    public Task<BookingAggregate?> FindAsync(BookingId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.Bookings.FirstOrDefaultAsync(b => b.Id == id && b.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetByClientAsync(TenantId tenantId, ClientId clientId, int skip, int take, CancellationToken cancellationToken)
        => await _db.Bookings.Where(b => b.TenantId == tenantId && b.ClientId == clientId).OrderBy(b => b.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantId == tenantId && b.RequestedAtUtc >= from && b.RequestedAtUtc <= to)
            .OrderByDescending(b => b.RequestedAtUtc)
            .ToListAsync(cancellationToken);

    public Task<int> CountByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(b => b.TenantId == tenantId && b.ClientId == clientId, cancellationToken);

    public async Task<IReadOnlyList<BookingAggregate>> GetByClientAcrossTenantsAsync(ClientId clientId, CancellationToken cancellationToken)
        => await _db.Bookings.Where(b => b.ClientId == clientId).OrderBy(b => b.Id).ToListAsync(cancellationToken);

    public Task<int> CountConfirmedByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(
            b => b.TenantId == tenantId
              && b.ClientId == clientId
              && b.Status == Domain.Entities.BookingStatus.Confirmed,
            cancellationToken);

    public async Task<IReadOnlyList<SlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantId == tenantId
                     && b.ClientId == clientId
                     && b.Status == Domain.Entities.BookingStatus.Confirmed)
            .Select(b => b.SlotId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.AnyAsync(
            b => b.TenantId == tenantId
              && b.ClientId == clientId
              && b.SlotId == slotId
              && b.Status != Domain.Entities.BookingStatus.Cancelled,
            cancellationToken);

    public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => _db.Bookings.CountAsync(
            b => b.TenantId == tenantId
              && b.SlotId == slotId
              && b.Status == Domain.Entities.BookingStatus.Confirmed,
            cancellationToken);

    public async Task<IReadOnlyDictionary<SlotId, int>> CountConfirmedForSlotsAsync(
        IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return new Dictionary<SlotId, int>();

        // ids.Contains(b.SlotId) over a value-object id list translates to SQL IN — the same pattern
        // ClientRepository/ScheduleSlotRepository use. Cross-tenant by design (see IBookingRepository).
        var ids = slotIds.Distinct().ToList();
        var counts = await _db.Bookings
            .Where(b => ids.Contains(b.SlotId) && b.Status == Domain.Entities.BookingStatus.Confirmed)
            .GroupBy(b => b.SlotId)
            .Select(g => new { SlotId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return counts.ToDictionary(x => x.SlotId, x => x.Count);
    }

    public async Task<IReadOnlyList<BookingAggregate>> GetBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => await _db.Bookings
            .Where(b => b.TenantId == tenantId && b.SlotId == slotId)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

    public Task AddAsync(BookingAggregate booking, CancellationToken cancellationToken)
    {
        _db.Bookings.Add(booking);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
