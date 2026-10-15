// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>
/// The notes students left on a class, for the LEADER of that class — the only reader (DEC-355 item 11, #7675).
/// This module cannot tell who leads a class; the caller (Web) resolves that and asks only for its own slot.
/// The note is deliberately NOT on <c>BookingDto</c> or on any list the space or another student can open.
/// </summary>
public sealed record GetSlotStudentNotesQuery(TenantId TenantId, SlotId SlotId);

public sealed record SlotStudentNoteDto(BookingId BookingId, ClientId ClientId, string Note);

public sealed class GetSlotStudentNotesHandler
{
    private readonly IBookingRepository _bookings;

    public GetSlotStudentNotesHandler(IBookingRepository bookings) => _bookings = bookings;

    public async Task<IReadOnlyList<SlotStudentNoteDto>> HandleAsync(
        GetSlotStudentNotesQuery query, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetBySlotAsync(query.TenantId, query.SlotId, cancellationToken).ConfigureAwait(false);

        // A cancelled booking has left the class; its note is not the leader's to read any more.
        return bookings
            .Where(b => b.TenantIdOrNull == query.TenantId
                        && b.Status != BookingStatus.Cancelled
                        && !string.IsNullOrWhiteSpace(b.StudentNote))
            .Select(b => new SlotStudentNoteDto(b.Id, b.ClientId, b.StudentNote!))
            .ToList();
    }
}
