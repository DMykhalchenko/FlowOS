// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7328 / #8673 — the walk-in rollback window runs from the instant the walk-in handler confirmed the booking to
// the instant the compensation handler reads, both from the injected clock, so the window is testable end to end.
public sealed class CancelWalkInBookingHandlerTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 12, 9, 0, 0, TimeSpan.Zero);

    private readonly TenantId _tenant = TenantId.New();
    private readonly FakeBookingRepository _repo = new();
    private readonly MutableClock _clock = new(Start);

    private async Task<BookingId> WalkInAsync()
    {
        var dto = await new CreateWalkInBookingHandler(_repo, clock: _clock).HandleAsync(
            new CreateWalkInBookingCommand(_tenant, ClientId.New(), SlotId.New(), SlotCapacity: 5,
                TenantSuspended: false, BookerIsSlotInstructor: false, SlotStatusIsBookingOpen: true),
            default);
        return new BookingId(dto.Id);
    }

    [Fact]
    public async Task WithinTheRollbackWindow_TheWalkInIsWithdrawnAtTheClocksInstant()
    {
        var id = await WalkInAsync();
        _clock.Now = Start + BookingAggregate.WalkInRollbackWindow;

        await new CancelWalkInBookingHandler(_repo, _clock).HandleAsync(new CancelWalkInBookingCommand(_tenant, id), default);

        var booking = (await _repo.FindAsync(id, _tenant, default))!;
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.Equal(BookingCancellationReasons.WalkInAdmissionFailed, booking.CancellationReasonCode);
    }

    [Fact]
    public async Task PastTheRollbackWindow_TheWalkInIsRefusedAndStaysConfirmed()
    {
        var id = await WalkInAsync();
        _clock.Now = Start + BookingAggregate.WalkInRollbackWindow + TimeSpan.FromSeconds(1);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new CancelWalkInBookingHandler(_repo, _clock).HandleAsync(new CancelWalkInBookingCommand(_tenant, id), default));

        Assert.Equal("booking.walk_in_rollback_not_allowed", ex.Message);
        Assert.Equal(BookingStatus.Confirmed, (await _repo.FindAsync(id, _tenant, default))!.Status);
    }

    private sealed class MutableClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
