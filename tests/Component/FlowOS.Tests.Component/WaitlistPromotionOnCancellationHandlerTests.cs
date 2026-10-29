using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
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

    // The cancellation under test — the seat being offered, and the promotion's natural key (#2575).
    private static readonly BookingId CancelledBooking = BookingId.New();

    [Fact]
    public async Task CancellingABooking_PromotesTheFirstPersonWaiting()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        var handler = Build(capacity: 10, confirmed: 9, queue: [waiting], out var waitlist);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Promoted, waiting.Status);
        Assert.Equal(CancelledBooking, waiting.PromotedForBookingId);
        await waitlist.Received(1).TrySavePromotionAsync(waiting, Arg.Any<CancellationToken>());
    }

    // The capacity guard: a cancellation whose seat has ALREADY been taken again (someone rebooked, or
    // the event is retried late) promotes nobody. This is not covered by the replay test above — there
    // the seat is still free and the idempotency key is what refuses — and it is the branch that keeps a
    // student from being told a place opened in a class that is full, then dropped from the queue for it.
    [Fact]
    public async Task WhenTheSeatIsAlreadyTakenAgain_PromotesNobody()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        var handler = Build(capacity: 10, confirmed: 10, queue: [waiting], out var waitlist);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, waiting.Status);
        await waitlist.DidNotReceive().TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>());
    }

    // Delivery is at-least-once: the drain WILL sometimes hand over the same cancellation twice (a crash
    // between the send and the stamp is enough). A replay must not promote a SECOND person off the queue
    // — one seat, one promotion.
    //
    // This test used to assert that by mocking the booking count back up to capacity, commenting "after
    // the first promotion the seat is taken again". NOTHING TAKES THE SEAT: a promotion creates no
    // booking, because the seat is not held (owner ruling 2026-07-12). So the mock described a world the
    // domain does not implement, the test passed, and the replay promoted the second person in real life
    // — #2575, found by running it against a database instead of against a substitute that agreed with it.
    //
    // What actually makes the replay safe is the promotion's natural key: it records WHICH cancellation
    // it answered, under a unique index. Here the seat is still free (confirmed 9 of 10, exactly as it
    // stays in production) and the repository reports the seat already answered.
    [Fact]
    public async Task ReplayingTheSameCancellation_PromotesNobodyElse()
    {
        var first = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        var second = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 2, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        first.TryPromote(membershipValid: true, CancelledBooking, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var handler = Build(capacity: 10, confirmed: 9, queue: [first, second], out var waitlist);

        await handler.HandleAsync(CancellationMessage(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, second.Status);
        await waitlist.DidNotReceive().TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task WhenTheSlotIsGone_NothingHappens()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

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
        await waitlist.DidNotReceive().TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>());
    }

    private WaitlistPromotionOnCancellationHandler Build(
        int capacity, int confirmed, WaitlistEntry[] queue, out IWaitlistRepository waitlist, BookingSubject[]? holdersOfASeat = null)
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

        foreach (var holder in holdersOfASeat ?? [])
            bookings.HasActiveBookingForSlotAsync(Arg.Any<TenantId>(), holder, Arg.Any<SlotId>(), Arg.Any<CancellationToken>()).Returns(true);

        waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.GetQueuedBySlotAsync(Arg.Any<TenantId>(), Arg.Any<SlotId>(), Arg.Any<CancellationToken>())
                .Returns(queue.Where(e => e.Status == WaitlistStatus.Queued).ToList());

        // The lookup ANSWERS FROM THE ENTRIES THEMSELVES — it searches for the one whose recorded
        // PromotedForBookingId matches the booking asked about, exactly as the unique index does.
        //
        // A stub that returned `alreadyPromoted` for Arg.Any<BookingId> would be a tautology: it would
        // keep saying "already answered" even if TryPromote stopped recording the key at all, or if the
        // repository queried the wrong column — and the replay test would pass while the fix was gone.
        // Ask the aggregate what it actually wrote.
        waitlist.FindPromotedForBookingAsync(Arg.Any<TenantId>(), Arg.Any<BookingId>(), Arg.Any<CancellationToken>())
                .Returns(call => queue.FirstOrDefault(e => e.PromotedForBookingId == call.ArgAt<BookingId>(1)));

        waitlist.TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>()).Returns(true);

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
                BookingId = new { Value = CancelledBooking.Value },
                ClientId = new { Value = Guid.NewGuid() },
                SlotId = new { Value = _slot.Value },
                OccurredAtUtc = DateTimeOffset.UtcNow,
                ReasonCode = "client.cancel",
            }),
            DateTimeOffset.UtcNow);

    // #6311 / DEC-119 — a venue-less booking's cancellation serializes TenantId as JSON null. There is no
    // studio and so no waitlist; the handler must leave the message handled instead of dereferencing the
    // null (which would throw and be retried, poisoning the message for its other subscribers). The event
    // is the REAL one a venue-less booking raises, not a hand-built payload.
    [Fact]
    public async Task VenuelessCancellation_PromotesNobody_AndDoesNotThrow()
    {
        var waiting = WaitlistEntry.Join(_tenant, ClientId.New(), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        var handler = Build(capacity: 10, confirmed: 9, queue: [waiting], out var waitlist);
        var venueless = OutboxMessage.For(
            null,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCancelled(
                null, FlowOS.Modules.Booking.Domain.ValueObjects.BookingId.New(), FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New()), _slot, DateTimeOffset.UtcNow, "slot_owner_cancelled")),
            DateTimeOffset.UtcNow);

        await handler.HandleAsync(venueless, CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, waiting.Status);
        await waitlist.DidNotReceiveWithAnyArgs().TrySavePromotionAsync(default!, default);
    }

    // #7480 / DEC-282 (#8781) — a practitioner's class in a studio's hall: the cancellation carries the hall's tenant and the student's actor, and
    // the class's queue is a queue of actors under that same tenant. The freed seat is offered to the first of THEM — before this the handler
    // returned early and nobody waiting for a practitioner's class was ever offered a seat.
    [Fact]
    public async Task RentedHallCancellation_OffersTheSeatToTheFirstActorInTheQueue()
    {
        var first = ActorEntry(PlatformActorId.New(), position: 1);
        var second = ActorEntry(PlatformActorId.New(), position: 2);
        var handler = Build(capacity: 10, confirmed: 9, queue: [first, second], out var waitlist);

        await handler.HandleAsync(RentedHallCancellation(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Promoted, first.Status);
        Assert.Equal(WaitlistStatus.Queued, second.Status);
        Assert.Equal(BookingSubjectKind.PlatformActor, first.SubjectKind);
        await waitlist.Received(1).TrySavePromotionAsync(first, Arg.Any<CancellationToken>());
    }

    // A replay of the same hall cancellation answers the seat once, as for a client (#2575): the second actor is not offered a seat already offered.
    [Fact]
    public async Task RentedHallCancellation_Replayed_PromotesNobodyElse()
    {
        var first = ActorEntry(PlatformActorId.New(), position: 1);
        var second = ActorEntry(PlatformActorId.New(), position: 2);
        var handler = Build(capacity: 10, confirmed: 9, queue: [first, second], out var waitlist);

        await handler.HandleAsync(RentedHallCancellation(), CancellationToken.None);
        await handler.HandleAsync(RentedHallCancellation(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Promoted, first.Status);
        Assert.Equal(WaitlistStatus.Queued, second.Status);
        await waitlist.Received(1).TrySavePromotionAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>());
    }

    // An actor who already holds a seat in the class is passed over, exactly as a client is (#8667).
    [Fact]
    public async Task RentedHallCancellation_SkipsAnActorWhoAlreadyHoldsASeat()
    {
        var holder = PlatformActorId.New();
        var held = ActorEntry(holder, position: 1);
        var next = ActorEntry(PlatformActorId.New(), position: 2);
        var handler = Build(capacity: 10, confirmed: 9, queue: [held, next], out _, holdersOfASeat: [BookingSubject.OfActor(holder)]);

        await handler.HandleAsync(RentedHallCancellation(), CancellationToken.None);

        Assert.Equal(WaitlistStatus.Queued, held.Status);
        Assert.Equal(WaitlistStatus.Promoted, next.Status);
    }

    // The studio's own class is unchanged: a client's cancellation promotes the first CLIENT in the queue (CancellingABooking_PromotesTheFirstPersonWaiting above).
    private WaitlistEntry ActorEntry(PlatformActorId actor, int position) =>
        WaitlistEntry.Join(_tenant, BookingSubject.OfActor(actor), _slot, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position, slotStartUtc: new DateTimeOffset(2030, 1, 6, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero), bookerHasActiveBooking: false);

    private OutboxMessage RentedHallCancellation() =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
            JsonSerializer.Serialize(new FlowOS.Modules.Booking.Domain.Events.BookingCancelled(
                _tenant, CancelledBooking, BookingSubject.OfActor(PlatformActorId.New()), _slot, new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero), "client_request")),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
}
