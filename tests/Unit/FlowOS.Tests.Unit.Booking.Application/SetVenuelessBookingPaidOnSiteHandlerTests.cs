// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #11577 layer 3 (D52-X43a) — marking «оплачено» on the spot and taking it back, through the slot: the booking is found by its slot, an unknown booking is not found, and the domain's guard is what refuses the rest.
public sealed class SetVenuelessBookingPaidOnSiteHandlerTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(10);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static async Task<(FakeBookingRepository Repo, BookingAggregate Booking)> ASeededSeatAsync(bool confirm = true)
    {
        var repo = new FakeBookingRepository();
        var booking = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: ClassStart, nowUtc: Now);
        if (confirm)
            booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        await repo.AddAsync(booking, CancellationToken.None);
        return (repo, booking);
    }

    [Fact]
    public async Task Marking_StoresTheMark_WithTheClocksTime()
    {
        var (repo, booking) = await ASeededSeatAsync();

        await new SetVenuelessBookingPaidOnSiteHandler(repo, new FixedClock())
            .HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(booking.Id, booking.SlotId, Paid: true), CancellationToken.None);

        Assert.Equal(Now, booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task TakingItBack_ClearsTheMark()
    {
        var (repo, booking) = await ASeededSeatAsync();
        var handler = new SetVenuelessBookingPaidOnSiteHandler(repo, new FixedClock());
        await handler.HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(booking.Id, booking.SlotId, Paid: true), CancellationToken.None);

        await handler.HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(booking.Id, booking.SlotId, Paid: false), CancellationToken.None);

        Assert.Null(booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task ABookingOfAnotherSlot_IsNotFound_AndNothingIsMarked()
    {
        var (repo, booking) = await ASeededSeatAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new SetVenuelessBookingPaidOnSiteHandler(repo, new FixedClock())
            .HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(booking.Id, SlotId.New(), Paid: true), CancellationToken.None));

        Assert.Equal("booking.not_found", ex.Message);
        Assert.Null(booking.PaidOnSiteAtUtc);
    }

    [Fact]
    public async Task ASeatThatIsOnlyRequested_IsRefusedByTheDomain()
    {
        var (repo, booking) = await ASeededSeatAsync(confirm: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new SetVenuelessBookingPaidOnSiteHandler(repo, new FixedClock())
            .HandleAsync(new SetVenuelessBookingPaidOnSiteCommand(booking.Id, booking.SlotId, Paid: true), CancellationToken.None));

        Assert.Equal("booking.invalid_transition", ex.Message);
    }
}
