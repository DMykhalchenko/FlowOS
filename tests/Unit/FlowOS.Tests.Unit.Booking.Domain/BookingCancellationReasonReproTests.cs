// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// AUD-BOOK-004 — REPRODUCTION, EXPECTED TO FAIL until the finding is fixed (docs/audit/booking-audit.md).
//
// The reason a booking was cancelled is text a person types — the student's cancel sheet (a required text
// input, EventDetail.razor), the staff and teacher booking card (BookingDetail.razor) and the admin API —
// and it travels as `ReasonCode` into the booking row and into the BookingCancelled outbox payload, a log
// that is never edited. #7675 kept the student's NOTE out of that log for exactly this reason
// (BookingStudentNoteSet: «a note in the log would have been a second, unerasable copy»); the cancel
// reason has no such protection. A blank one is also not a domain error: it escapes as ArgumentException,
// which the API door does not translate (the two UIs refuse a blank themselves).
//
// Not skipped and not to be deleted: they move into the fix PR, where they must pass. How the fix splits a
// system code (read by consumers, e.g. `class_cancelled`) from what a person typed is the maintainer's call.
[Trait("Reproduction", "AUD-BOOK-004")]
public class BookingCancellationReasonReproTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = ClassStart.AddDays(-2);

    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            Tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    [Fact]
    public void Cancel_WithABlankReason_IsADomainError()
    {
        var booking = ConfirmedBooking();

        Assert.Throws<InvalidOperationException>(
            () => booking.Cancel(Now, ClassStart, TimeSpan.FromHours(1), "   "));
    }

    [Fact]
    public void ATypedCancellationReason_IsNotCarriedIntoTheOutboxPayload()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(Now, ClassStart, TimeSpan.FromHours(1), "my knee is injured");
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());

        var json = JsonSerializer.Serialize(cancelled, cancelled.GetType());

        Assert.DoesNotContain("knee", json);
    }
}
