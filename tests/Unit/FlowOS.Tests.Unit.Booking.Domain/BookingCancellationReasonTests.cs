// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #8669 / AUD-BOOK-004 — a typed cancellation reason stays out of the outbox payload; a system code stays in it.
public class BookingCancellationReasonTests
{
    private static readonly DateTimeOffset ClassStart = new(2026, 11, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = ClassStart.AddDays(-2);

    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        return booking;
    }

    private static BookingCancelled Cancel(BookingAggregate booking, string reason)
    {
        booking.Cancel(Now, ClassStart, TimeSpan.FromHours(1), reason);
        return Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Cancel_WithABlankReason_ThrowsTheDottedKey_AndChangesNothing(string reason)
    {
        var booking = ConfirmedBooking();

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Cancel(Now, ClassStart, TimeSpan.FromHours(1), reason));

        Assert.Equal("booking.cancellation_reason_required", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Empty(booking.DomainEvents.OfType<BookingCancelled>());
    }

    [Theory]
    [InlineData("client_request")]
    [InlineData("reschedule")]
    [InlineData("host_added_in_error")]
    [InlineData("payment_expired")]
    public void ASystemCode_StaysInThePayload(string code)
    {
        var booking = ConfirmedBooking();

        var cancelled = Cancel(booking, code);

        Assert.Equal(code, cancelled.ReasonCode);
        Assert.Null(cancelled.ReasonText);
        Assert.Contains($"\"ReasonCode\":\"{code}\"", JsonSerializer.Serialize(cancelled, cancelled.GetType()));
        Assert.Equal(code, booking.CancellationReasonCode);
    }

    [Fact]
    public void ATypedReason_IsKeptOnTheBooking_AndTheEventCarriesOnlyTheGenericCode()
    {
        var booking = ConfirmedBooking();

        var cancelled = Cancel(booking, "  my knee is injured ");

        Assert.Equal("my knee is injured", booking.CancellationReasonCode);
        Assert.Equal("other", cancelled.ReasonCode);
        Assert.Equal("my knee is injured", cancelled.ReasonText);
    }

    [Fact]
    public void ATypedReason_IsDescribedIntoTheExport_ButNotSerialised()
    {
        var booking = ConfirmedBooking();
        var cancelled = Cancel(booking, "my knee is injured");

        var recorder = new Recorder();
        cancelled.Describe(recorder);

        Assert.Equal("my knee is injured", recorder.Fields["reason"]);
        Assert.Equal("other", recorder.Fields["reason_code"]);
        Assert.DoesNotContain("knee", JsonSerializer.Serialize(cancelled, cancelled.GetType()));
    }

    [Fact]
    public void Erasing_ClearsATypedReason_AndKeepsASystemCode()
    {
        var typed = ConfirmedBooking();
        typed.Cancel(Now, ClassStart, TimeSpan.FromHours(1), "my knee is injured");
        var system = ConfirmedBooking();
        system.Cancel(Now, ClassStart, TimeSpan.FromHours(1), "client_request");

        Assert.True(typed.HoldsPersonalText);
        Assert.False(system.HoldsPersonalText);

        typed.ErasePersonalNote();
        system.ErasePersonalNote();

        Assert.Null(typed.CancellationReasonCode);
        Assert.False(typed.HoldsPersonalText);
        Assert.Equal("client_request", system.CancellationReasonCode);
    }

    private sealed class Recorder : IPersonalDataWriter, IPersonalDataRecord
    {
        public Dictionary<string, string?> Fields { get; } = new(StringComparer.Ordinal);

        public IPersonalDataRecord About(PersonalDataSubject subject, string section) => this;

        public IPersonalDataRecord Field(string name, string? value)
        {
            Fields[name] = value;
            return this;
        }

        public IPersonalDataRecord Field(string name, DateTimeOffset value) => Field(name, value.ToString("O"));
    }
}
