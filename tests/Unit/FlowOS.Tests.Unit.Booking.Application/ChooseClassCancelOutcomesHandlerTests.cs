// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// DEC-405 / #10302 — the choices land on the live bookings of this slot in this tenant, and nowhere else.
public sealed class ChooseClassCancelOutcomesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private readonly FakeBookingRepository _repository = new();
    private readonly TenantId _tenant = TenantId.New();
    private readonly SlotId _slot = SlotId.New();

    private async Task<BookingAggregate> LiveBookingAsync(TenantId tenant, SlotId slot)
    {
        var booking = BookingAggregate.Create(
            tenant, ClientId.New(), slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddHours(5), nowUtc: Now.AddDays(-2));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        await _repository.AddAsync(booking, CancellationToken.None);
        return booking;
    }

    [Fact]
    public async Task ChoosesForTheListedLiveBookings_AndLeavesTheOthersWithNoChoice()
    {
        var chosen = await LiveBookingAsync(_tenant, _slot);
        var untouched = await LiveBookingAsync(_tenant, _slot);

        var count = await new ChooseClassCancelOutcomesHandler(_repository).HandleAsync(
            new ChooseClassCancelOutcomesCommand(_tenant, _slot,
                new Dictionary<BookingId, ClassCancelOutcome> { [chosen.Id] = ClassCancelOutcome.Move }),
            CancellationToken.None);

        Assert.Equal(1, count);
        Assert.Equal(ClassCancelOutcome.Move, chosen.ClassCancelOutcome);
        Assert.Null(untouched.ClassCancelOutcome);
    }

    [Fact]
    public async Task ABookingOfAnotherTenant_IsNeverTouched_EvenWhenItsIdIsInTheMap()
    {
        var foreign = await LiveBookingAsync(TenantId.New(), _slot);

        var count = await new ChooseClassCancelOutcomesHandler(_repository).HandleAsync(
            new ChooseClassCancelOutcomesCommand(_tenant, _slot,
                new Dictionary<BookingId, ClassCancelOutcome> { [foreign.Id] = ClassCancelOutcome.OneClassMembership }),
            CancellationToken.None);

        Assert.Equal(0, count);
        Assert.Null(foreign.ClassCancelOutcome);
    }

    [Fact]
    public async Task ACancelledBooking_IsSkipped()
    {
        var booking = await LiveBookingAsync(_tenant, _slot);
        booking.CancelBecauseClassCancelled(Now);

        var count = await new ChooseClassCancelOutcomesHandler(_repository).HandleAsync(
            new ChooseClassCancelOutcomesCommand(_tenant, _slot,
                new Dictionary<BookingId, ClassCancelOutcome> { [booking.Id] = ClassCancelOutcome.Move }),
            CancellationToken.None);

        Assert.Equal(0, count);
    }
}
