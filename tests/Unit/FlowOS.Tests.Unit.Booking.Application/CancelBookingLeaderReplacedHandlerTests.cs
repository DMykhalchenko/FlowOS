// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7385 — the handler reads the booking of the tenant, hands the slot's facts to the aggregate, and saves; a booking of another tenant is not found.
public sealed class CancelBookingLeaderReplacedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(5);

    private readonly TenantId _tenant = TenantId.New();
    private readonly FakeBookingRepository _repo = new();

    private async Task<BookingAggregate> ConfirmedAsync()
    {
        var booking = BookingAggregate.Create(
            _tenant, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now.AddDays(-2));
        booking.Confirm(5, false, Now);
        await _repo.AddAsync(booking, default);
        return booking;
    }

    [Fact]
    public async Task ABookingMadeBeforeTheReplacement_IsCancelledWithTheLeaderReplacedReason()
    {
        var booking = await ConfirmedAsync();

        var dto = await new CancelBookingLeaderReplacedHandler(_repo)
            .HandleAsync(new CancelBookingLeaderReplacedCommand(_tenant, booking.Id, ClassStart, Now.AddMinutes(-10)), default);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.LeaderReplaced, booking.CancellationReasonCode);
        Assert.Equal(booking.Id.Value, dto.Id);
    }

    [Fact]
    public async Task ASlotWhoseLeaderWasNeverReplaced_RefusesAndLeavesTheBooking()
    {
        var booking = await ConfirmedAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingLeaderReplacedHandler(_repo).HandleAsync(new CancelBookingLeaderReplacedCommand(_tenant, booking.Id, ClassStart, null), default));

        Assert.Equal("booking.class_leader_not_replaced", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Fact]
    public async Task AnotherTenantsBooking_IsNotFound()
    {
        var booking = await ConfirmedAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelBookingLeaderReplacedHandler(_repo)
                .HandleAsync(new CancelBookingLeaderReplacedCommand(TenantId.New(), booking.Id, ClassStart, Now.AddMinutes(-10)), default));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }
}
