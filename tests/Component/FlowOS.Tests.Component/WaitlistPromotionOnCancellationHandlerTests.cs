using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #2559 — cancelling a booking never offered the freed seat to anyone.
//
// The assertion that matters is not "the handler exists" or "a method was called". It is that THE QUEUE
// MOVES: a person who was waiting is Promoted, in a real aggregate, by a real transition with its real
// guards. Everything else about this fix is plumbing around that one fact.
public sealed class WaitlistPromotionOnCancellationHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly SlotId _slot = SlotId.New();

    [Fact]
    public async Task CancellingABooking_PromotesTheFirstPersonWaiting()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        var handler = Build(capacity: 10, confirmed: 9, queue: [waiting], out var waitlist);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Promoted, waiting.Status);
        await waitlist.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // Delivery is at-least-once: the drain WILL sometimes hand over the same cancellation twice (a crash
    // between the send and the stamp is enough). A replay must not promote a SECOND person off the queue
    // — one seat, one promotion. Nothing guards that up in the handler, deliberately: `TryPromote` refuses
    // an entry that is not Queued, so the aggregate itself is what makes the replay harmless. The guard
    // lives where it can actually be enforced rather than in a check that races with itself.
    [Fact]
    public async Task ReplayingTheSameCancellation_PromotesNobodyElse()
    {
        var first = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);
        var second = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 2);

        // After the first promotion the seat is taken again, so the count is back at capacity.
        var handler = Build(capacity: 10, confirmed: 10, queue: [first, second], out _);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, first.Status);
        Assert.Equal(WaitlistStatus.Queued, second.Status);
    }

    [Fact]
    public async Task WhenTheSlotIsGone_NothingHappens()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, slotAtCapacity: true, duplicateWaitlistEntry: false, nextPosition: 1);

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
             .Returns((ScheduleSlot?)null);

        var waitlist = Substitute.For<IWaitlistRepository>();
        var bookings = Substitute.For<IBookingRepository>();
        var handler = new WaitlistPromotionOnCancellationHandler(
            new PromoteFromWaitlistHandler(waitlist, bookings),
            new GetClassAvailabilityQueryHandler(slots),
            bookings);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, waiting.Status);
        await waitlist.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private WaitlistPromotionOnCancellationHandler Build(
        int capacity, int confirmed, WaitlistEntry[] queue, out IWaitlistRepository waitlist)
    {
        var slot = ScheduleSlot.Create(
            _tenant, "Ранкова практика",
            new Modules.Scheduling.Domain.ValueObjects.TimeRange(
                DateTimeOffset.UtcNow.AddHours(4), DateTimeOffset.UtcNow.AddHours(5)),
            capacity, "Hatha Yoga", HallId.New());

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);

        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotAsync(Arg.Any<TenantId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
                .Returns(confirmed);

        waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetQueuedBySlotAsync(Arg.Any<TenantId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
                .Returns(queue);

        return new WaitlistPromotionOnCancellationHandler(
            new PromoteFromWaitlistHandler(waitlist, bookings),
            new GetClassAvailabilityQueryHandler(slots),
            bookings);
    }

    private OutboxMessage CancellationMessage() =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new
            {
                TenantId = new { Value = _tenant.Value },
                BookingId = new { Value = Guid.NewGuid() },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = _slot.Value },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = "client.cancel",
            }),
            DateTimeOffset.UtcNow);
}
