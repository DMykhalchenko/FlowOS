// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Commands;

// #7675 / DEC-355 item 11 — the student writes (or clears) the note the leader of the class reads.
// `ClientId` is the CALLER's own client: a note is set on one's own booking and on nobody else's, and a
// booking that is not theirs is reported as not found rather than as forbidden — the id of another
// person's booking is not a thing to confirm exists.
public sealed record SetBookingStudentNoteCommand(
    TenantId TenantId, ClientId ClientId, BookingId BookingId, string? Note);

public sealed class SetBookingStudentNoteHandler
{
    private readonly IBookingRepository _bookings;
    private readonly TimeProvider _clock;

    public SetBookingStudentNoteHandler(IBookingRepository bookings, TimeProvider? clock = null)
    {
        _bookings = bookings;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task HandleAsync(SetBookingStudentNoteCommand command, CancellationToken cancellationToken)
    {
        var booking = await _bookings
            .FindAsync(command.BookingId, command.TenantId, cancellationToken).ConfigureAwait(false);

        if (booking is null || booking.TenantIdOrNull != command.TenantId || booking.Subject.Id != command.ClientId.Value)
            throw new InvalidOperationException("booking.not_found");

        booking.SetStudentNote(command.Note, _clock.GetUtcNow());
        await _bookings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
