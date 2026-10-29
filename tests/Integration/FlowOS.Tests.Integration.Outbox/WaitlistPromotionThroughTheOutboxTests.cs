using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Web.Booking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Integration.Outbox;

// #2555 — THE WAITLIST NEVER MOVED, AND EVERY TEST WE HAD SAID IT DID.
//
// #2559 wired the reaction and covered it with component tests. Those tests mock every repository and,
// worse, they HAND-BUILD the event's JSON as an anonymous object shaped the way the handler expects:
//
//     JsonSerializer.Serialize(new { TenantId = new { Value = ... }, SlotId = new { Value = ... }, ... })
//
// So the handler is checked against a payload written to agree with it. Nothing in that suite ever
// serialises a real `BookingCancelled`, and nothing routes a real event through the real drainer. Had
// the event's shape differed from the handler's private `BookingCancelledPayload` record by one field
// name, all three tests would still be green and the queue would still never move — the exact defect
// #2555 reports, surviving its own regression test.
//
// This test removes the agreement. It cancels a REAL booking, lets the REAL interceptor serialise the
// REAL event into Postgres, and runs the REAL drainer, which routes by `GetType().FullName` against the
// handler's hardcoded `EventType` string. Nothing here is told what the payload looks like. Four links
// are load-bearing and NONE of them were covered before:
//
//   1. `BookingCancelled` serialises into a shape the handler can actually read.
//   2. The type name the interceptor writes equals the string the handler subscribes with.
//   3. The drainer finds the subscriber and calls it.
//   4. The promotion PERSISTS — the queue moves in the database, not just in an aggregate in memory.
//
// The assertion is the one a waiting student would recognise: they were queued, a seat freed, and now
// they are Promoted — read back from a fresh context that shares nothing with the one that wrote it.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class WaitlistPromotionThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private static readonly TimeSpan CancellationWindow = TimeSpan.FromHours(2);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _tenant = new(Guid.NewGuid());

    public WaitlistPromotionThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private BookingDbContext Bookings() => new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task CancellingABooking_MovesTheQueue_AllTheWayThroughTheEventLog()
    {
        var waiting = ClientId.New();

        var (slotId, cancelled) = await SeedFullSlotWithSomeoneWaitingAsync(capacity: 2, waiting);

        // The cancellation. Nothing after this line tells anything what to do — the event is the only
        // thing that travels.
        await using (var db = Bookings())
        {
            var booking = await db.Bookings.SingleAsync(b => b.Id == cancelled);
            booking.Cancel(DateTimeOffset.UtcNow, ClassStartUtc, CancellationWindow, "client_request");
            await db.SaveChangesAsync();
        }

        var handled = await DrainAsync();

        Assert.Equal(1, handled);
        Assert.Equal(WaitlistStatus.Promoted, await StatusOfAsync(waiting, slotId));
    }

    // The promotion is itself a domain event, and it lands in the same log — so the notification #2550
    // built can finally have something to carry. Before this fix `WaitlistPromoted` could not be raised
    // at all: nothing ever called the transition that raises it.
    [Fact]
    public async Task ThePromotion_RaisesItsOwnEventIntoTheLog()
    {
        var (_, cancelled) = await SeedFullSlotWithSomeoneWaitingAsync(capacity: 2, ClientId.New());

        await using (var db = Bookings())
        {
            var booking = await db.Bookings.SingleAsync(b => b.Id == cancelled);
            booking.Cancel(DateTimeOffset.UtcNow, ClassStartUtc, CancellationWindow, "client_request");
            await db.SaveChangesAsync();
        }

        await DrainAsync();

        await using var log = Log();
        // No StringComparison overload: it does not translate to SQL, and the point of this test is that
        // the row is read back from Postgres rather than filtered in memory after the fact.
        var promoted = await log.Messages
            .Where(m => m.TenantId == _tenant && m.EventType.EndsWith("WaitlistPromoted"))
            .ToListAsync();

        Assert.Single(promoted);
    }

    // Delivery is at-least-once, so the drain WILL hand over the same cancellation twice. One seat, one
    // promotion: the second person stays queued. The component suite asserts this against mocks that
    // report a capacity it was told to report; here the count comes from the bookings table itself.
    [Fact]
    public async Task ReplayingTheSameCancellation_DoesNotPromoteASecondPerson()
    {
        var first = ClientId.New();
        var second = ClientId.New();

        var (slotId, cancelled) = await SeedFullSlotWithSomeoneWaitingAsync(capacity: 2, first, second);

        await using (var db = Bookings())
        {
            var booking = await db.Bookings.SingleAsync(b => b.Id == cancelled);
            booking.Cancel(DateTimeOffset.UtcNow, ClassStartUtc, CancellationWindow, "client_request");
            await db.SaveChangesAsync();
        }

        await DrainAsync();

        // Replay: hand the drainer the very same event row again, exactly as a crash between the call
        // and the stamp would.
        await ResetHandledStampAsync();
        await DrainAsync();

        Assert.Equal(WaitlistStatus.Promoted, await StatusOfAsync(first, slotId));
        Assert.Equal(WaitlistStatus.Queued, await StatusOfAsync(second, slotId));
    }

    private static DateTimeOffset ClassStartUtc => DateTimeOffset.UtcNow.AddHours(6);

    // A slot at capacity, every seat confirmed, and `waiting` queued behind it in order.
    // Returns the slot and the booking to cancel.
    private async Task<(SlotId Slot, BookingId ToCancel)> SeedFullSlotWithSomeoneWaitingAsync(
        int capacity, params ClientId[] waiting)
    {
        SlotId slotId;

        await using (var scheduling = Scheduling())
        {
            var slot = ScheduleSlot.Create(
                _tenant,
                "Ранкова практика",
                new Modules.Scheduling.Domain.ValueObjects.TimeRange(ClassStartUtc, ClassStartUtc.AddHours(1)),
                capacity,
                "Hatha Yoga",
                HallId.New());

            scheduling.ScheduleSlots.Add(slot);
            await scheduling.SaveChangesAsync();

            // Scheduling calls it ScheduleSlotId and Booking calls it SlotId: one guid, two names, and
            // the separation IS the module boundary the architecture tests enforce. Web is the only
            // place allowed to hold both ends — which is exactly why the reaction lives there.
            slotId = new SlotId(slot.Id.Value);
        }

        BookingId toCancel = default;

        await using (var db = Bookings())
        {
            for (var seat = 0; seat < capacity; seat++)
            {
                var booking = BookingAggregate.Create(_tenant, ClientId.New(), slotId, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
                booking.Confirm(remainingCapacity: capacity - seat, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
                db.Bookings.Add(booking);

                if (seat == 0)
                {
                    toCancel = booking.Id;
                }
            }

            var position = 1;
            foreach (var client in waiting)
            {
                db.WaitlistEntries.Add(WaitlistEntry.Join(
                    _tenant, client, slotId,
                    bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position++, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));
            }

            await db.SaveChangesAsync();
        }

        return (slotId, toCancel);
    }

    // The real drainer, the real reaction, the real repositories, against the real database. It is not
    // resolved from Program.cs's container, so it does NOT prove the DI registration — that claim belongs
    // to the composition, and the arrangement here is hand-built. What it proves is everything the
    // component suite cannot: that a real BookingCancelled, serialised by the real interceptor, is routed
    // by its real type name to this handler, and that the queue moves in Postgres as a result.
    private async Task<int> DrainAsync()
    {
        await using var bookingDb = Bookings();
        await using var schedulingDb = Scheduling();
        await using var log = Log();

        var bookings = new BookingRepository(bookingDb);
        var handler = new WaitlistPromotionOnCancellationHandler(
            new PromoteFromWaitlistHandler(new WaitlistRepository(bookingDb), bookings),
            new GetClassAvailabilityQueryHandler(new ScheduleSlotRepository(schedulingDb)),
            bookings);

        var drainer = new OutboxDrainer(
            log, [handler], TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

        return await drainer.DrainAsync(batchSize: 50, CancellationToken.None);
    }

    private async Task ResetHandledStampAsync()
    {
        await using var log = Log();
        await log.Messages
            .Where(m => m.TenantId == _tenant && m.EventType.EndsWith("BookingCancelled"))
            .ExecuteUpdateAsync(m => m.SetProperty(x => x.HandledAtUtc, (DateTimeOffset?)null));
    }

    private async Task<WaitlistStatus> StatusOfAsync(ClientId client, SlotId slot)
    {
        await using var fresh = Bookings();
        var entry = await fresh.WaitlistEntries
            .AsNoTracking()
            .SingleAsync(w => w.TenantId == _tenant && w.SubjectId == client.Value && w.SlotId == slot);

        return entry.Status;
    }
}
