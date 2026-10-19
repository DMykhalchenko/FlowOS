// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class BookingSlotLookup : IBookingSlotLookup
{
    private readonly BookingDbContext _db;

    public BookingSlotLookup(BookingDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<BookingId, Guid>> GetSlotIdsAsync(
        IReadOnlyCollection<BookingId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<BookingId, Guid>();

        var wanted = ids.Distinct().ToList();
        var rows = await _db.Bookings
            .AsNoTracking()
            .Where(b => wanted.Contains(b.Id))
            .Select(b => new { b.Id, b.SlotId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.SlotId.Value);
    }
}
