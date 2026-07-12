using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class WaitlistRepository : IWaitlistRepository
{
    private readonly BookingDbContext _db;

    public WaitlistRepository(BookingDbContext db) => _db = db;

    public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId, cancellationToken);

    public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e =>
                  e.TenantId == tenantId &&
                  e.ClientId == clientId &&
                  e.SlotId == slotId &&
                  e.Status == WaitlistStatus.Queued,
              cancellationToken);

    public async Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.WaitlistEntries
                    .Where(e => e.TenantId == tenantId && e.JoinedAtUtc >= from && e.JoinedAtUtc <= to)
                    .OrderBy(e => e.Position)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public async Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => await _db.WaitlistEntries
                    .Where(e => e.TenantId == tenantId && e.SlotId == slotId && e.Status == WaitlistStatus.Queued)
                    .OrderBy(e => e.Position)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .CountAsync(e => e.TenantId == tenantId && e.SlotId == slotId && e.Status == WaitlistStatus.Queued, cancellationToken);

    public async Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
    {
        var max = await _db.WaitlistEntries
            .Where(e => e.TenantId == tenantId && e.SlotId == slotId)
            .MaxAsync(e => (int?)e.Position, cancellationToken)
            .ConfigureAwait(false);
        return (max ?? 0) + 1;
    }

    public async Task AddAsync(WaitlistEntry entry, CancellationToken cancellationToken)
        => await _db.WaitlistEntries.AddAsync(entry, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
