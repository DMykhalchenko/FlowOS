// SPDX-License-Identifier: Apache-2.0
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// #7675 / DEC-355 item 11 — the student's note for the leader of the class. The Web layer is where the two
// things this module cannot know are decided: WHICH client the signed-in person is (CRM), and WHO leads the
// class (Scheduling). The note itself is Booking's, and reaches no other reader.
public sealed record StudentNoteView(Guid BookingId, Guid ClientId, string Note);

// The student's own note as the booked sheet shows it; «none yet» is an empty text.
public sealed record OwnStudentNote(string Note);

public interface IBookingStudentNoteClient
{
    /// <summary>The note on the student's OWN booking, for the booked sheet. Null when the booking is not theirs — the sheet then draws no row.</summary>
    Task<OwnStudentNote?> GetOwnAsync(Guid tenantId, Guid bookingId, PlatformActorId student, CancellationToken cancellationToken);

    /// <summary>The student writes (or, with an empty text, clears) the note on THEIR booking. False when the
    /// booking is not theirs or no longer takes a note — the two are not told apart on purpose.</summary>
    Task<bool> SetAsync(Guid tenantId, Guid bookingId, PlatformActorId student, string? note, CancellationToken cancellationToken);

    /// <summary>The notes of a class — for its LEADER only; anyone else gets an empty list, not a refusal that
    /// would confirm the class has notes.</summary>
    Task<IReadOnlyList<StudentNoteView>> GetForLeaderAsync(
        Guid tenantId, Guid slotId, PlatformActorId viewer, CancellationToken cancellationToken);
}
