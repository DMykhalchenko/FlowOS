// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #12188 / D52-X65 item 2 — the handler cancels a booking of THIS tenant and THIS slot with the space's code; another slot's or tenant's booking is not found.
public sealed class CancelBookingBySpaceHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(5);

    private readonly TenantId _tenant = TenantId.New();
    private readonly SlotId _slot = SlotId.New();
    private readonly FakeBookingRepository _repo = new();

    private async Task<BookingAggregate> ConfirmedAsync()
    {
        var booking = BookingAggregate.Create(
            _tenant, ClientId.New(), _slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now.AddDays(-2));
        booking.Confirm(5, false, Now.AddDays(-2));
        await _repo.AddAsync(booking, default);
        return booking;
    }

    [Fact]
    public async Task ABookingOfThisClass_IsCancelledWithTheSpacesCode()
    {
        var booking = await ConfirmedAsync();

        await new CancelBookingBySpaceHandler(_repo).HandleAsync(new CancelBookingBySpaceCommand(_tenant, booking.Id, _slot, ClassStart), default);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.CancelledBySpace, booking.CancellationReasonCode);
    }

    [Fact]
    public async Task ABookingOfAnotherClass_IsNotFound_AndStays()
    {
        var booking = await ConfirmedAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingBySpaceHandler(_repo).HandleAsync(new CancelBookingBySpaceCommand(_tenant, booking.Id, SlotId.New(), ClassStart), default));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public async Task AnotherTenantsBooking_IsNotFound()
    {
        var booking = await ConfirmedAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingBySpaceHandler(_repo).HandleAsync(new CancelBookingBySpaceCommand(TenantId.New(), booking.Id, _slot, ClassStart), default));

        Assert.Equal("booking.not_found", ex.Message);
    }
}
