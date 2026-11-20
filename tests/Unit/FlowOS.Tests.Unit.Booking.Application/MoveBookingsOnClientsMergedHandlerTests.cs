// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7486 / DEC-277 item 5 — the host's merge of two clients moves every booking of the retired one onto the survivor; a slot the
// survivor already holds an active booking for keeps the survivor's row and leaves the retired one where it is.
public sealed class MoveBookingsOnClientsMergedHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);
    private readonly ClientId _survivor = new(Guid.NewGuid());
    private readonly ClientId _retired = new(Guid.NewGuid());
    private readonly TimeProvider _clock = new FixedClock(Now);

    private static BookingAggregate BookingOf(ClientId client, SlotId slot) =>
        BookingAggregate.Create(Tenant, client, slot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(3), nowUtc: Now);

    private MoveBookingsOnClientsMergedCommand Command() => new(Tenant, _survivor, _retired);

    [Fact]
    public async Task EveryBookingOfTheRetiredClient_MovesToTheSurvivor_AndRaisesItsEvent()
    {
        var repository = new FakeBookingRepository();
        var first = BookingOf(_retired, new SlotId(Guid.NewGuid()));
        var second = BookingOf(_retired, new SlotId(Guid.NewGuid()));
        await repository.AddAsync(first, CancellationToken.None);
        await repository.AddAsync(second, CancellationToken.None);

        var result = await new MoveBookingsOnClientsMergedHandler(repository, _clock).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(2, result.Moved);
        Assert.Empty(result.Kept);
        Assert.Equal(_survivor, first.ClientId);
        Assert.Equal(_survivor, second.ClientId);
        var raised = Assert.Single(first.DomainEvents.OfType<BookingSubjectReassignedOnClientMerge>());
        Assert.Equal(_retired, raised.RetiredClientId);
    }

    [Fact]
    public async Task ACancelledBookingMovesToo_HistoryIsNotLeftOnTheTombstone()
    {
        var repository = new FakeBookingRepository();
        var cancelled = BookingOf(_retired, new SlotId(Guid.NewGuid()));
        cancelled.CancelBecauseClassCancelled(Now);
        await repository.AddAsync(cancelled, CancellationToken.None);

        var result = await new MoveBookingsOnClientsMergedHandler(repository, _clock).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(1, result.Moved);
        Assert.Equal(_survivor, cancelled.ClientId);
    }

    [Fact]
    public async Task ASlotTheSurvivorAlreadyHolds_KeepsTheSurvivorsRow_AndTheRetiredOneStays()
    {
        var repository = new FakeBookingRepository();
        var slot = new SlotId(Guid.NewGuid());
        var survivors = BookingOf(_survivor, slot);
        var retiredSame = BookingOf(_retired, slot);
        var retiredOther = BookingOf(_retired, new SlotId(Guid.NewGuid()));
        await repository.AddAsync(survivors, CancellationToken.None);
        await repository.AddAsync(retiredSame, CancellationToken.None);
        await repository.AddAsync(retiredOther, CancellationToken.None);

        var result = await new MoveBookingsOnClientsMergedHandler(repository, _clock).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(1, result.Moved);
        Assert.Equal(retiredSame.Id, Assert.Single(result.Kept));
        Assert.Equal(_retired, retiredSame.ClientId);
        Assert.Equal(_survivor, retiredOther.ClientId);
    }

    [Fact]
    public async Task ARerun_FindsNothingLeftToMove()
    {
        var repository = new FakeBookingRepository();
        await repository.AddAsync(BookingOf(_retired, new SlotId(Guid.NewGuid())), CancellationToken.None);
        var handler = new MoveBookingsOnClientsMergedHandler(repository, _clock);

        await handler.HandleAsync(Command(), CancellationToken.None);
        var again = await handler.HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, again.Moved);
    }

    [Fact]
    public async Task AnotherSpacesBookings_AreNotTouched()
    {
        var repository = new FakeBookingRepository();
        var other = BookingAggregate.Create(TenantId.New(), _retired, new SlotId(Guid.NewGuid()), false, false, true, Now.AddDays(3), Now);
        await repository.AddAsync(other, CancellationToken.None);

        var result = await new MoveBookingsOnClientsMergedHandler(repository, _clock).HandleAsync(Command(), CancellationToken.None);

        Assert.Equal(0, result.Moved);
        Assert.Equal(_retired, other.ClientId);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
