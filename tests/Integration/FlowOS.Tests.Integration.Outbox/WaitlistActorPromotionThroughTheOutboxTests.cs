// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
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

// DEC-282 (#8781) — the whole life of a practitioner's student in the queue of a class in a studio's hall, on a real Postgres through the real outbox:
// a seat frees (a real cancellation of an actor's booking), the real drainer routes the real event to the real reaction, the next ACTOR in the queue
// is Promoted and the offer event names them as an actor; then they book the seat (a real booking, a real BookingConfirmed) and the entry is Accepted.
// Nothing is told what a payload looks like — the interceptor writes it and the handlers read what it wrote (the lesson of #2555).
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class WaitlistActorPromotionThroughTheOutboxTests : IClassFixture<OutboxFixture>
{
    private static readonly TimeSpan CancellationWindow = TimeSpan.FromHours(2);
    // Fixed instants: the handlers read the real clock, so a class this far ahead is always upcoming, and no test reads a clock of its own.
    private static readonly DateTimeOffset ClassStartUtc = new(2099, 1, 2, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Earlier = ClassStartUtc.AddDays(-30);

    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);
    private readonly TenantId _hall = new(Guid.NewGuid());

    public WaitlistActorPromotionThroughTheOutboxTests(OutboxFixture db) => _db = db;

    private BookingDbContext Bookings() => new(new DbContextOptionsBuilder<BookingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private SchedulingDbContext Scheduling() => new(new DbContextOptionsBuilder<SchedulingDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private OutboxDbContext Log() => new(new DbContextOptionsBuilder<OutboxDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    [Fact]
    public async Task ACancelledActorSeat_IsOfferedToTheFirstActorInTheQueue_ThroughTheEventLog()
    {
        var first = PlatformActorId.New();
        var second = PlatformActorId.New();
        var (slotId, cancelled) = await SeedFullHallClassAsync(capacity: 2, first, second);

        await using (var db = Bookings())
        {
            var booking = await db.Bookings.SingleAsync(b => b.Id == cancelled);
            booking.Cancel(Earlier, ClassStartUtc, CancellationWindow, "client_request");
            await db.SaveChangesAsync();
        }

        await DrainAsync();

        Assert.Equal(WaitlistStatus.Promoted, await StatusOfAsync(first, slotId));
        Assert.Equal(WaitlistStatus.Queued, await StatusOfAsync(second, slotId));
        await using var log = Log();
        var offer = Assert.Single(await log.Messages
            .Where(m => m.TenantId == _hall && m.EventType.EndsWith("WaitlistPromoted")).ToListAsync());
        Assert.Contains(first.Value.ToString(), offer.Payload, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"SubjectKind\":1", offer.Payload);
    }

    [Fact]
    public async Task TheActorWhoBooksTheOfferedSeat_IsAccepted_ThroughTheEventLog()
    {
        var first = PlatformActorId.New();
        var (slotId, cancelled) = await SeedFullHallClassAsync(capacity: 2, first);
        await using (var db = Bookings())
        {
            var booking = await db.Bookings.SingleAsync(b => b.Id == cancelled);
            booking.Cancel(Earlier, ClassStartUtc, CancellationWindow, "client_request");
            await db.SaveChangesAsync();
        }

        await DrainAsync();
        Assert.Equal(WaitlistStatus.Promoted, await StatusOfAsync(first, slotId));

        // The offered actor takes the seat through the ordinary actor-on-a-hall-slot booking — no CRM client anywhere.
        await using (var db = Bookings())
        {
            var booking = BookingAggregate.CreateForActorOnTenantSlot(
                first, _hall, slotId, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: ClassStartUtc, nowUtc: Earlier);
            booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, Earlier);
            db.Bookings.Add(booking);
            await db.SaveChangesAsync();
        }

        await DrainAsync();

        Assert.Equal(WaitlistStatus.Accepted, await StatusOfAsync(first, slotId));
        await using var log = Log();
        Assert.Single(await log.Messages
            .Where(m => m.TenantId == _hall && m.EventType.EndsWith("WaitlistPromotionAccepted")).ToListAsync());
    }

    private async Task<(SlotId Slot, BookingId ToCancel)> SeedFullHallClassAsync(int capacity, params PlatformActorId[] waiting)
    {
        SlotId slotId;
        await using (var scheduling = Scheduling())
        {
            var slot = ScheduleSlot.Create(
                _hall, "Практика орендаря",
                new Modules.Scheduling.Domain.ValueObjects.TimeRange(ClassStartUtc, ClassStartUtc.AddHours(1)),
                capacity, "Hatha Yoga", HallId.New());
            scheduling.ScheduleSlots.Add(slot);
            await scheduling.SaveChangesAsync();
            slotId = new SlotId(slot.Id.Value);
        }

        BookingId toCancel = default;
        await using (var db = Bookings())
        {
            for (var seat = 0; seat < capacity; seat++)
            {
                var booking = BookingAggregate.CreateForActorOnTenantSlot(
                    PlatformActorId.New(), _hall, slotId, slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                    slotStartUtc: ClassStartUtc, nowUtc: Earlier);
                booking.Confirm(remainingCapacity: capacity - seat, duplicateActiveBooking: false, Earlier);
                db.Bookings.Add(booking);
                if (seat == 0)
                    toCancel = booking.Id;
            }

            var position = 1;
            foreach (var actor in waiting)
            {
                db.WaitlistEntries.Add(WaitlistEntry.Join(
                    _hall, BookingSubject.OfActor(actor), slotId, bookerIsSlotInstructor: false, slotAtCapacity: true,
                    duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: position++, slotStartUtc: ClassStartUtc,
                    nowUtc: Earlier, bookerHasActiveBooking: false));
            }

            await db.SaveChangesAsync();
        }

        return (slotId, toCancel);
    }

    private async Task DrainAsync()
    {
        await using var bookingDb = Bookings();
        await using var schedulingDb = Scheduling();
        await using var log = Log();

        var bookings = new BookingRepository(bookingDb);
        var waitlist = new WaitlistRepository(bookingDb);
        IOutboxEventHandler[] handlers =
        [
            new WaitlistPromotionOnCancellationHandler(
                new PromoteFromWaitlistHandler(waitlist, bookings),
                new GetClassAvailabilityQueryHandler(new ScheduleSlotRepository(schedulingDb)),
                bookings),
            new CloseWaitlistEntryOnBookingConfirmedHandler(new CloseQueuedEntryOnBookingHandler(waitlist)),
        ];

        // A few rounds: a handler's own work raises the next event (the promotion), and the drain takes one batch per call.
        for (var round = 0; round < 3; round++)
            await new OutboxDrainer(log, handlers, TimeProvider.System, NullLogger<OutboxDrainer>.Instance)
                .DrainAsync(batchSize: 50, CancellationToken.None);
    }

    private async Task<WaitlistStatus> StatusOfAsync(PlatformActorId actor, SlotId slot)
    {
        await using var fresh = Bookings();
        return (await fresh.WaitlistEntries.AsNoTracking()
            .SingleAsync(w => w.TenantId == _hall && w.SubjectId == actor.Value && w.SlotId == slot)).Status;
    }
}
