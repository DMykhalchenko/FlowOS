using BookingBookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// A confirmed booking creates the booking and RAISES BookingCreated — it no longer sends the
// notification itself (ADR-0015, #2550). The notification rides the outbox: the event is committed in
// the booking's own transaction and BookingConfirmedNotificationHandler sends it off the log, so the
// message cannot be lost by a crash between the commit and a follow-up call, as it could under #1965.
//
// The notification repository is still wired here — as a WITNESS, not a collaborator: these tests now
// assert that nothing is written to it from this layer at all.
public sealed class EventDetailClientTests
{
    // These two tests used to assert that RegisterAsync ITSELF requested the booking.confirmed
    // notification, and that a failure of that request did not roll the booking back (#1965).
    //
    // Both are obsolete, and deleting them silently would hide what changed. The notification is no
    // longer sent from here at all: Booking.Create raises BookingCreated, the outbox records it in the
    // booking's own transaction, and BookingConfirmedNotificationHandler sends it off the log
    // (ADR-0015, #2550). The old try/catch could lose the message with no trace — a crash between the
    // booking's commit and that line left the student booked and never told, with nothing recording
    // that anything was owed. So the second test's question ("does a failed notification break the
    // booking?") no longer has a subject: there is no notification call here to fail.
    //
    // What must be true HERE now is narrower and stronger: the booking is created, and it carries the
    // event that owes the student a message.
    [Fact]
    public async Task RegisterAsync_Confirmed_CreatesTheBooking_CarryingTheEventThatOwesTheStudentAMessage()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);

        var booking = Assert.Single(bookings.Added);
        var resolvedClient = Assert.Single(clients.Added);

        var created = Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
        Assert.Equal(tenantId, created.TenantId);
        Assert.Equal(booking.Id, created.BookingId);
        Assert.Equal(resolvedClient.Id.Value, created.ClientId.Value);

        // And nothing is sent from the Web client any more — the log is the only path.
        Assert.Empty(notifications.Added);
    }

    // #8370 — a seat the student chose to settle later (here a studio with no online provider, so the studio is the only place) carries the choice, for the owner's roster to say «на місці».
    [Fact]
    public async Task RegisterAsync_ASeatSettledAtTheStudio_CarriesThePayAtStudioChoice()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var bookings = new FakeBookingRepository();

        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository());

        await client.RegisterAsync(slotId.Value, new PlatformActorId(Guid.NewGuid()), BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.True(Assert.Single(bookings.Added).PayAtStudioChosen);
    }

    // #7377 / DEC-233 — the student's choice on a hybrid class reaches the booking; with none, the hall.
    [Theory]
    [InlineData(AttendanceMode.Online, AttendanceMode.Online)]
    [InlineData(AttendanceMode.InPerson, AttendanceMode.InPerson)]
    [InlineData(null, AttendanceMode.InPerson)]
    public async Task RegisterAsync_AHybridClass_BooksTheChosenModeAndTheHallWhenNoneWasChosen(AttendanceMode? chosen, AttendanceMode expected)
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, format: ClassFormat.Hybrid));
        var bookings = new FakeBookingRepository();
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository());

        var outcome = await client.RegisterAsync(slotId.Value, new PlatformActorId(Guid.NewGuid()), BookingPayTiming.PayAfter, chosen, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Equal(expected, Assert.Single(bookings.Added).AttendanceMode);
    }

    [Fact]
    public async Task RegisterAsync_AnOnlineOnlyClass_BooksOnline_WhateverTheCallerSent()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, format: ClassFormat.Online));
        var bookings = new FakeBookingRepository();
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository());

        var outcome = await client.RegisterAsync(slotId.Value, new PlatformActorId(Guid.NewGuid()), BookingPayTiming.PayAfter, AttendanceMode.InPerson, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Equal(AttendanceMode.Online, Assert.Single(bookings.Added).AttendanceMode);
    }

    [Fact]
    public async Task GetAsync_AHybridClass_CountsTheHallsSeatsOverInPersonBookingsOnly()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, capacity: 10, format: ClassFormat.Hybrid));
        var bookings = new FakeBookingRepository { ConfirmedCountForSlot = 8, InPersonCountForSlot = 3 };
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(Tenant.Create(tenantId, "Syntez", "syntez")));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.True(detail.IsHybrid);
        Assert.Equal(7, detail.HallRemaining);
        Assert.Equal(8, detail.Booked);
    }

    // #7480 — a practitioner's class in this studio's hall (flag on) is booked as the student's actor under the hall's tenant: no CRM client
    // is resolved (FakeClientRepository records every one added) and the studio's own booking handler is never reached.
    [Fact]
    public async Task RegisterAsync_APractitionersClassInTheHall_IsBookedAsTheActor_NoStudioClient()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
        SetId(slot, slotId);
        var slots = new FakeScheduleSlotRepository(slot);
        var clients = new FakeClientRepository();
        var stored = new List<FlowOS.Modules.Booking.Domain.Entities.Booking>();
        var actorBookings = Substitute.For<IBookingRepository>();
        actorBookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(),
                Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
        actorBookings.HasActiveBookingForSlotByActorAsync(
                Arg.Any<PlatformActorId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(false);
        actorBookings.CountConfirmedForSlotsAsync(
                Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>>(
                new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>()));
        actorBookings.AddAsync(Arg.Do<FlowOS.Modules.Booking.Domain.Entities.Booking>(stored.Add), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        var flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(true);
        await using var outboxDb = new OutboxDbContext(
            new DbContextOptionsBuilder<OutboxDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);
        outboxDb.Messages.Add(OutboxMessage.For(tenantId, "test.marker", "{}", new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero)));
        await outboxDb.SaveChangesAsync();
        var drained = new SpyOutboxEventHandler("test.marker");
        var drainer = new OutboxDrainer(outboxDb, [drained], new FixedClock(), NullLogger<OutboxDrainer>.Instance);

        var client = BuildClient(slots, clients, new FakeBookingRepository(), new FakeNotificationRepository(),
            extraServices: services =>
            {
                services.AddScoped(_ => drainer);
                services.AddScoped<IScheduleSlotRepository>(_ => slots);
                services.AddScoped(_ => new FlowOS.Web.Booking.ActorSlotBooker(
                    new CreateVenuelessBookingHandler(actorBookings, new FixedClock()),
                    new CreateBookingForActorOnTenantSlotHandler(actorBookings, new FixedClock()),
                    flags));
            });

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.True(drained.Invoked);   // #11737 — the order of a class in a hall exists by the time the sheet reloads
        Assert.Empty(clients.Added);
        var booking = Assert.Single(stored);
        Assert.Equal(actorId.Value, booking.SubjectId);
        Assert.Equal(tenantId, booking.TenantIdOrNull);
    }

    // #11737 — the booked sheet of a class in a rented hall: the class has the hall's tenant, the booking is the student's actor and there is no studio client to look through.
    [Fact]
    public async Task GetMyBookingIdAsync_AClassInARentedHall_FindsTheActorsOwnBooking()
    {
        var student = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(tenantId, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        SetId(slot, slotId);
        var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForActorOnTenantSlot(
            student, tenantId, new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId.Value), slotOwnerIsPractitioner: true,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: start.AddDays(-3));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: start.AddDays(-3));
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(student, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Domain.Entities.Booking>>([booking]));
        var client = BuildClient(new FakeScheduleSlotRepository(slot), new FakeClientRepository(), bookings, new FakeNotificationRepository());

        var id = await client.GetMyBookingIdAsync(slotId.Value, student, CancellationToken.None);

        Assert.Equal(booking.Id.Value, id);
        Assert.True(await client.IsMyBookingActorKeyedAsync(booking.Id.Value, student, CancellationToken.None));
        Assert.False(await client.IsMyBookingActorKeyedAsync(Guid.NewGuid(), student, CancellationToken.None));
    }

    // #11744 — «зараз» on a practitioner's class in a hall is owed its checkout, as on a studio's class (#5569); «пізніше», no provider and a free class owe none.
    [Theory]
    [InlineData(BookingPayTiming.PayNow, true, 35_000L, RegisterOutcome.BookedPaymentDue)]
    [InlineData(BookingPayTiming.PayAfter, true, 35_000L, RegisterOutcome.Booked)]
    [InlineData(BookingPayTiming.PayNow, false, 35_000L, RegisterOutcome.Booked)]
    [InlineData(BookingPayTiming.PayNow, true, null, RegisterOutcome.Booked)]
    public async Task RegisterAsync_APractitionersClassInTheHall_HonoursPayNow(BookingPayTiming timing, bool providerConnected, long? price, RegisterOutcome expected)
    {
        var (client, slotId, _) = RentedHallBookingFixture(price, providerConnected);

        var outcome = await client.RegisterAsync(slotId.Value, new PlatformActorId(Guid.NewGuid()), timing, CancellationToken.None);

        Assert.Equal(expected, outcome);
    }

    // #11744 — the actor route books without a studio membership, so the sheet of such a class offers none and asks the studio nothing about the viewer; a studio's own
    // class (the route flag off) is asked as before.
    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 3)]
    public async Task TheStudiosMembership_IsNotAskedAboutOnAPractitionersClassInTheHall(bool routeByOwner, int studioReads)
    {
        var clients = Substitute.For<IClientRepository>();
        var (client, slotId, tenantId) = RentedHallBookingFixture(35_000L, providerConnected: true, routeByOwner, clients);
        var viewer = new PlatformActorId(Guid.NewGuid());

        Assert.False(await client.HasUsableMembershipAsync(tenantId.Value, slotId.Value, viewer, CancellationToken.None));
        Assert.False(await client.HoldsNonCoveringMembershipAsync(tenantId.Value, slotId.Value, viewer, CancellationToken.None));
        Assert.Null(await client.GetMembershipVisitsLeftAfterAsync(tenantId.Value, slotId.Value, viewer, CancellationToken.None));
        Assert.Equal(FlowOS.Web.Booking.TrialEligibility.None, await client.GetTrialEligibilityAsync(slotId.Value, viewer, CancellationToken.None));

        // Three membership reads, and the trial's own read of the client where the class has a discipline.
        Assert.Equal(routeByOwner ? studioReads : studioReads + 1,
            clients.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(IClientRepository.FindByLinkedActorAsync)));
    }

    private static (EventDetailClient Client, ScheduleSlotId SlotId, TenantId Tenant) RentedHallBookingFixture(
        long? priceKopecks, bool providerConnected, bool routeByOwner = true, IClientRepository? clients = null)
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var start = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()), priceKopecks: priceKopecks);
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
        SetId(slot, slotId);
        var slots = new FakeScheduleSlotRepository(slot);
        var actorBookings = Substitute.For<IBookingRepository>();
        actorBookings.ExecuteUnderSlotCapacityLockAsync(
                Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(),
                Arg.Any<Func<CancellationToken, Task<VenuelessBookingDto>>>(), Arg.Any<CancellationToken>())
            .Returns(ci => ci.Arg<Func<CancellationToken, Task<VenuelessBookingDto>>>()(ci.Arg<CancellationToken>()));
        actorBookings.CountConfirmedForSlotsAsync(
                Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>>(
                new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>()));
        var flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(routeByOwner);

        var client = BuildClient(slots, clients ?? new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Optional, onlineProviderConnected: providerConnected,
            extraServices: services =>
            {
                services.AddScoped<IScheduleSlotRepository>(_ => slots);
                services.AddScoped(_ => new FlowOS.Web.Booking.ActorSlotBooker(
                    new CreateVenuelessBookingHandler(actorBookings, new FixedClock()),
                    new CreateBookingForActorOnTenantSlotHandler(actorBookings, new FixedClock()),
                    flags));
            });
        return (client, slotId, tenantId);
    }

    // #11698 — the sheet of a class held in a rented hall names its owner (apart from the owner of a class with no studio) and «hall · space»; a draft that only plans the hall names the same place.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GetAsync_AClassOfARenter_NamesTheHallAndItsSpace(bool plannedOnly)
    {
        var owner = PlatformActorId.New();
        var tenantId = TenantId.New();
        var hall = FlowOS.Modules.Scheduling.Domain.Entities.Hall.Create(tenantId, "Камерний зал", 12);
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var range = new TimeRange(start, start.AddHours(1));
        ScheduleSlot slot;
        if (plannedOnly)
        {
            slot = ScheduleSlot.CreateDraft(null, "Ранкова йога", SlotOwner.Practitioner(owner), range, 10, "Hatha");
            slot.PlanLeasedHall(new PlannedLeasedHall(tenantId, hall.Id));
        }
        else
        {
            slot = ScheduleSlot.Create(tenantId, "Ранкова йога", range, 10, "Hatha", hall.Id, ownedBy: SlotOwner.Practitioner(owner));
        }

        var slots = new FakeScheduleSlotRepository(slot);
        var halls = Substitute.For<IHallRepository>();
        halls.FindAsync(hall.Id, tenantId, Arg.Any<CancellationToken>()).Returns(hall);
        var tenants = Substitute.For<ITenantRepository>();
        tenants.FindAsync(tenantId, Arg.Any<CancellationToken>()).Returns(FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(tenantId, "Простір Дихання", "prostir-dykhannia"));
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>>(new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>()));
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(), tenantRepository: tenants, practitionerProfileRepository: profiles,
            extraServices: services =>
            {
                services.AddScoped<IScheduleSlotRepository>(_ => slots);
                services.AddScoped(_ => halls);
                services.AddScoped(_ => new GetEventDetailHandler(slots, new ThrowingStudioInstructorRepository(), halls));
            });

        var detail = await client.GetAsync(slot.Id.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("Камерний зал · Простір Дихання", detail.RentedPlace);
        Assert.Equal(plannedOnly ? null : owner.Value, detail.RentedOwnerActorId);
        Assert.Equal(plannedOnly ? owner.Value : null, detail.OwnerActorId);
    }

    // #12796 — the sheet offers «Записатися» on an open flag: for a class with no studio it is the slot's own status.
    [Theory]
    [InlineData("open", true)]
    [InlineData("draft", false)]
    [InlineData("cancelled", false)]
    public async Task GetAsync_AClassWithNoStudio_IsOpenForBookingOnlyWhileItsStatusSaysSo(string state, bool expected)
    {
        var owner = PlatformActorId.New();
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.CreateDraft(null, "Ранкова йога", SlotOwner.Practitioner(owner), new TimeRange(start, start.AddHours(1)), 10, "Hatha");
        slot.SetPlace("Київ, парк", null, start.AddDays(-2));
        if (state != "draft") slot.OpenBooking(nowUtc: start.AddDays(-2));
        if (state == "cancelled") slot.Cancel("host_cancelled", start.AddDays(-1));

        var slots = new FakeScheduleSlotRepository(slot);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.CountConfirmedForSlotsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>>(new Dictionary<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId, int>()));
        var halls = Substitute.For<IHallRepository>();
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(), practitionerProfileRepository: Substitute.For<IPractitionerProfileRepository>(),
            extraServices: services =>
            {
                services.AddScoped<IScheduleSlotRepository>(_ => slots);
                services.AddScoped(_ => halls);
                services.AddScoped(_ => new GetEventDetailHandler(slots, new ThrowingStudioInstructorRepository(), halls));
            });

        var detail = await client.GetAsync(slot.Id.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Null(detail.TenantId);
        Assert.Equal(expected, detail.IsBookingOpen);
    }

    // DEC-282 (#8781) — a practitioner's FULL class in this studio's hall (flag on): the person queues as their own actor under the hall's tenant,
    // the studio's CRM is never touched, and the entry names no client. Before this the call answered Failed.
    [Fact]
    public async Task JoinWaitlistAsync_APractitionersClassInTheHall_QueuesTheActor_NoStudioClient()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var (slots, slotId) = HallClassSlots(tenantId);
        var clients = new FakeClientRepository();
        var queued = new List<WaitlistEntry>();
        var waitlist = RecordingWaitlist(queued);

        var client = BuildClient(slots, clients, new FakeBookingRepository { ConfirmedCountForSlot = 10 }, new FakeNotificationRepository(),
            extraServices: services => HallRoute(services, slots, new FakeBookingRepository { ConfirmedCountForSlot = 10 }, waitlist, flagOn: true));

        var outcome = await client.JoinWaitlistAsync(slotId.Value, actorId, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Waitlisted, outcome);
        Assert.Empty(clients.Added);
        var entry = Assert.Single(queued);
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor, entry.SubjectKind);
        Assert.Equal(actorId.Value, entry.SubjectId);
        Assert.Equal(tenantId, entry.TenantId);
    }

    // The same class with the flag off is a studio-client queue exactly as it was: a CRM client is resolved and the entry is theirs.
    [Fact]
    public async Task JoinWaitlistAsync_APractitionersClassInTheHall_FlagOff_QueuesAStudioClient()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var (slots, slotId) = HallClassSlots(tenantId);
        var clients = new FakeClientRepository();
        var queued = new List<WaitlistEntry>();
        var waitlist = RecordingWaitlist(queued);

        var client = BuildClient(slots, clients, new FakeBookingRepository { ConfirmedCountForSlot = 10 }, new FakeNotificationRepository(),
            extraServices: services => HallRoute(services, slots, new FakeBookingRepository { ConfirmedCountForSlot = 10 }, waitlist, flagOn: false));

        var outcome = await client.JoinWaitlistAsync(slotId.Value, actorId, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Waitlisted, outcome);
        Assert.Single(clients.Added);
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, Assert.Single(queued).SubjectKind);
    }

    private static (FakeScheduleSlotRepository Slots, ScheduleSlotId SlotId) HallClassSlots(TenantId tenantId)
    {
        var slotId = ScheduleSlotId.New();
        var start = new DateTimeOffset(2030, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Hatha", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New(),
            ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        slot.OpenBooking(nowUtc: new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));
        SetId(slot, slotId);
        return (new FakeScheduleSlotRepository(slot), slotId);
    }

    private static IWaitlistRepository RecordingWaitlist(List<WaitlistEntry> queued)
    {
        var waitlist = Substitute.For<IWaitlistRepository>();
        waitlist.FindQueuedAsync(Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject>(),
                Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<WaitlistEntry?>(null));
        waitlist.GetNextPositionAsync(Arg.Any<TenantId>(), Arg.Any<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(1));
        waitlist.AddAsync(Arg.Do<WaitlistEntry>(queued.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        waitlist.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
        return waitlist;
    }

    private static void HallRoute(
        ServiceCollection services, FakeScheduleSlotRepository slots, FakeBookingRepository bookings, IWaitlistRepository waitlist, bool flagOn)
    {
        var flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(flagOn);
        services.AddScoped<IScheduleSlotRepository>(_ => slots);
        services.AddScoped(_ => new FlowOS.Web.Booking.ActorSlotBooker(null!, null!, flags));
        services.AddScoped<JoinWaitlistHandler>(_ => new JoinWaitlistHandler(waitlist, bookings));
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2030, 1, 5, 9, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task RegisterAsync_SlotFull_ReturnsFailed_NoNotificationRaised()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, capacity: 1));
        var bookings = new FakeBookingRepository { ConfirmedCountForSlot = 1 };
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, new FakeClientRepository(), bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Failed, outcome);
        Assert.Empty(notifications.Added);
    }

    // #4353 — fast-follow on #4343/#4349: that fix added SlotStatusIsBookingOpen and proved it at the
    // DOMAIN level (BookingTests), but every RegisterAsync fixture here was patched with .OpenBooking(),
    // so no component test exercised RegisterAsync itself against a real Cancelled slot. This does.
    [Fact]
    public async Task RegisterAsync_SlotCancelled_ReturnsFailed_NoBookingCreated()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slot = SeedSlot(tenantId, slotId);
        slot.Cancel("studio_closed", DateTimeOffset.UtcNow);
        var slots = new FakeScheduleSlotRepository(slot);
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Failed, outcome);
        Assert.Empty(bookings.Added);
        Assert.Empty(notifications.Added);
    }

    // #3745 — caught in review on PR #3759 (Yoda): this path is reachable from /calendar, /me/event/{id},
    // /me/feed — every one [Authorize] only, none scoped to the public storefront — so it reaches
    // CreateBookingCommand independently of the storefront's own refusal and must carry the same gate.
    [Fact]
    public async Task RegisterAsync_TenantBookingClosed_ReturnsBookingNotOpen_MintsNoClient_NoNotificationRaised()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications, bookingOpen: false);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        // #3812 — BookingNotOpen, not Failed: distinguishing this from a real error is the whole fix,
        // so EventDetail.razor can surface the studio's actual opening date instead of a generic notice.
        Assert.Equal(RegisterOutcome.BookingNotOpen, outcome);
        Assert.Empty(bookings.Added);
        // The gate is checked BEFORE a CRM client is minted — a refused visitor leaves no trace, the
        // same rule #3006 applies to the instructor-books-own-class refusal.
        Assert.Empty(clients.Added);
        Assert.Empty(notifications.Added);
    }

    // D52-X51 (#10525), DEC-432 ruling E (#12166) — signing in by any way is enough to book: a Telegram account has neither a
    // confirmed email nor a phone. The fixture's UserManager throws on any read, so the door asks the account for neither.
    [Fact]
    public async Task RegisterAsync_NeitherEmailNorPhoneConfirmed_Books()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Single(bookings.Added);
    }

    // The waitlist is the same act as a seat, so it admits the same people. The default fixture wires a waitlist
    // repository that throws with NotSupportedException on first touch, and a UserManager that throws with InvalidOperationException
    // on any read: only the first one is reached.
    [Fact]
    public async Task JoinWaitlistAsync_NeitherEmailNorPhoneConfirmed_IsNotRefused()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            client.JoinWaitlistAsync(slotId.Value, actorId, CancellationToken.None));
    }

    // Control for the two above: the default fixture books, so they cannot pass by refusing nothing for another reason.
    [Fact]
    public async Task RegisterAsync_DefaultFixture_CreatesTheBooking()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Single(bookings.Added);
    }

    // DEC-133 (#5894) — the prod failure: a phone-keyed account (no email) could not book at all; the CRM
    // client refused the phone number it was handed as an email and the exception killed the circuit.
    [Fact]
    public async Task RegisterAsync_PhoneKeyedAccountWithNoEmail_Books()
    {
        var slotId = ScheduleSlotId.New();
        var bookings = new FakeBookingRepository();
        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(TenantId.New(), slotId)), new FakeClientRepository(), bookings,
            new FakeNotificationRepository(),
            extraServices: s => s.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(
                _ => new FixedLinkedClientCommandLookup(email: null, phone: "+380501234567")));

        var outcome = await client.RegisterAsync(
            slotId.Value, new PlatformActorId(Guid.NewGuid()), BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Single(bookings.Added);
    }

    // A CRM refusal is answered like any other refused booking, never thrown past the client.
    [Fact]
    public async Task RegisterAsync_CrmRefusesTheClient_ReturnsFailed_InsteadOfThrowing()
    {
        var slotId = ScheduleSlotId.New();
        var bookings = new FakeBookingRepository();
        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(TenantId.New(), slotId)), new FakeClientRepository(), bookings,
            new FakeNotificationRepository(),
            extraServices: s => s.AddLogging().AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(
                _ => new FixedLinkedClientCommandLookup(email: null, phone: null)));

        var outcome = await client.RegisterAsync(
            slotId.Value, new PlatformActorId(Guid.NewGuid()), BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Failed, outcome);
        Assert.Empty(bookings.Added);
    }

    // Control: a tenant nobody gated must keep booking exactly as before — RegisterAsync_Confirmed above
    // already asserts this, but restated here with the same fake to make the pairing explicit.
    [Fact]
    public async Task RegisterAsync_TenantBookingOpen_CreatesTheBooking()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications, bookingOpen: true);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.Single(bookings.Added);
    }

    // #3675 — a booked page reloading itself (LoadAsync, right after RegisterAsync returns) used to race
    // the BACKGROUND OutboxDrainWorker (5s idle poll): BookingConfirmed hadn't drained yet, so the Order
    // OwesPayment reads didn't exist, and the «Оплатити» key never rendered — only a page reload MINUTES
    // later (by which point the worker had caught up) showed it. This proves the fix directly: when an
    // OutboxDrainer is available, RegisterAsync drains it inline before returning, so a message pending at
    // the moment of the call is handled by the time the caller's own next read runs — no background tick
    // required. Uses a marker event/handler rather than a real BookingConfirmed payload: what this test
    // owns is "RegisterAsync reaches the drainer", not the interceptor wiring that writes real rows (that
    // is exercised elsewhere, e.g. PaymentHandoffScenario).
    [Fact]
    public async Task RegisterAsync_DrainsAnyPendingOutboxMessage_BeforeReturning()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        await using var outboxDb = new OutboxDbContext(
            new DbContextOptionsBuilder<OutboxDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options);
        outboxDb.Messages.Add(OutboxMessage.For(tenantId, "test.marker", "{}", DateTimeOffset.UtcNow));
        await outboxDb.SaveChangesAsync();

        var handler = new SpyOutboxEventHandler("test.marker");
        var drainer = new OutboxDrainer(outboxDb, [handler], TimeProvider.System, NullLogger<OutboxDrainer>.Instance);

        var client = BuildClient(slots, clients, bookings, notifications, extraServices: services =>
            services.AddScoped(_ => drainer));

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
        Assert.True(handler.Invoked);
    }

    private sealed class SpyOutboxEventHandler(string eventType) : IOutboxEventHandler
    {
        public bool Invoked { get; private set; }
        public string EventType { get; } = eventType;

        public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
        {
            Invoked = true;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task JoinWaitlistAsync_TenantBookingClosed_ReturnsBookingNotOpen_MintsNoClient()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var clients = new FakeClientRepository();
        var bookings = new FakeBookingRepository();
        var notifications = new FakeNotificationRepository();

        var client = BuildClient(slots, clients, bookings, notifications, bookingOpen: false);

        var outcome = await client.JoinWaitlistAsync(slotId.Value, actorId, CancellationToken.None);

        // #3812 — BookingNotOpen, not Failed: the surface collapsed this into the same generic outcome
        // as every other error, which is what showed the student «Не вдалося записатися» instead of the
        // studio's actual opening date.
        Assert.Equal(RegisterOutcome.BookingNotOpen, outcome);
        Assert.Empty(clients.Added);
    }

    // #6767 — an individual session has one seat and no queue. The control is the same full one-seat slot as a
    // CLASS: it queues, so a refusal here can only be the event type's doing and not the fixture's.
    [Theory]
    [InlineData(ScheduleEventType.Individual, RegisterOutcome.Failed, 0)]
    [InlineData(ScheduleEventType.Class, RegisterOutcome.Waitlisted, 1)]
    public async Task JoinWaitlistAsync_FullOneSeatSlot_QueuesOnlyWhenItIsNotIndividual(
        ScheduleEventType eventType, RegisterOutcome expected, int queued)
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, capacity: 1, eventType: eventType));
        var bookings = new FakeBookingRepository { ConfirmedCountForSlot = 1 };
        var waitlist = Substitute.For<IWaitlistRepository>();

        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(),
            extraServices: services => services.AddScoped(_ => new JoinWaitlistHandler(waitlist, bookings)));

        var outcome = await client.JoinWaitlistAsync(slotId.Value, actorId, CancellationToken.None);

        Assert.Equal(expected, outcome);
        await waitlist.Received(queued).AddAsync(Arg.Any<WaitlistEntry>(), Arg.Any<CancellationToken>());
    }

    // #6767 — the staff/API waitlist doors (WaitlistClient, POST /bookings/waitlist) learn the event type from
    // here, never from a request body.
    [Theory]
    [InlineData(ScheduleEventType.Individual, true)]
    [InlineData(ScheduleEventType.Class, false)]
    public async Task SlotStartLookup_ReportsWhetherTheSlotIsIndividual(ScheduleEventType eventType, bool expected)
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slot = SeedSlot(tenantId, slotId, capacity: eventType == ScheduleEventType.Individual ? 1 : 10, eventType: eventType);
        var repository = Substitute.For<IScheduleSlotRepository>();
        repository.FindAsync(slotId, tenantId, Arg.Any<CancellationToken>()).Returns(slot);
        var lookup = new SlotStartLookup(new GetSlotsByIdsQueryHandler(repository), repository);

        var facts = await lookup.FindBookingFactsAsync(tenantId, slotId.Value, CancellationToken.None);

        Assert.Equal(expected, facts!.Value.IsIndividual);
    }

    // #3812 — GetAsync must carry the SAME gate the dock's withholding branch and the tap-time refusal
    // both act on, or the three can disagree about whether the studio is open. Sourced from the Tenant
    // read the storefront (StudioNapProfile/StudioPublicHomeClient) already uses for #3745/#3763.
    [Fact]
    public async Task GetAsync_TenantBookingNotYetOpen_CarriesGateAndOpeningDate()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var opensAt = DateTimeOffset.UtcNow.AddDays(5);
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");
        tenant.SetBookingOpensAt(opensAt);

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.False(detail!.IsBookingOpen);
        Assert.Equal(opensAt, detail.BookingOpensAtUtc);
    }

    // ── #7776 — the place's conditions strip, read through GetPlaceConditionsHandler ──

    private const string ConditionsCatalogue = """
        { "version": "v1",
          "disciplines": [ { "name": "Vinyasa", "element": "Wood" } ],
          "groups": [ { "key": "safety", "kind": "Amenity", "nameUk": "Безпека", "nameEn": "Safety" } ],
          "entries": [
            { "key": "power.generator", "kind": "Amenity", "group": "safety", "nameUk": "Генератор", "nameEn": "Generator" },
            { "key": "safety.first_aid", "kind": "Amenity", "group": "safety", "nameUk": "Аптечка", "nameEn": "First-aid kit" } ] }
        """;

    private static Action<ServiceCollection> WithPlaceConditions(
        FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository places) =>
        services =>
        {
            services.AddScoped(_ => places);
            services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICatalogueReader>(
                _ => FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCatalogueReader.FromJson(ConditionsCatalogue));
            services.AddScoped<FlowOS.Modules.Platform.Application.Places.GetPlaceConditionsHandler>();
        };

    [Fact]
    public async Task GetAsync_PlaceWithDeclaredConditions_CarriesTheirNames()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var place = FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics.Create(tenantId);
        place.SetAmenities(
            [FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("power.generator"),
             FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("safety.first_aid")],
            [], "owner", DateTimeOffset.UtcNow);
        var places = Substitute.For<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
        places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics?>(place));
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");

        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId)), new FakeClientRepository(),
            new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant), extraServices: WithPlaceConditions(places));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal(2, detail!.ConditionsTotal);
        Assert.Equal(2, detail.ConditionBadges!.Count);
    }

    [Fact]
    public async Task GetAsync_APlaceReadThatFails_IsNoStrip_NotAClassSheetThatWillNotOpen()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var places = Substitute.For<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
        places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns<Task<FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics?>>(
                _ => throw new InvalidOperationException("the place read failed"));
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");

        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId)), new FakeClientRepository(),
            new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant), extraServices: WithPlaceConditions(places));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        // The model arrived — the booking surface opens — and carries no strip.
        Assert.NotNull(detail);
        Assert.Equal(0, detail!.ConditionsTotal);
        Assert.Empty(detail.ConditionBadges ?? []);
    }

    // ---- #10379 / DEC-409 — the planned outage of the premises' queue, as information on the class sheet --------------------------------------------------------

    // The schedule and the reader's clock are both taken from the seeded slot's own start, so «today» is the class's Kyiv date and nothing here reads the wall clock.
    private static FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule WholeDayOutage(string region, string queue, DateTimeOffset classStart)
    {
        var date = FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindowReader.LocalDate(classStart);
        return new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule(
            region,
            classStart.AddHours(-1),
            new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindow>>>
            {
                [date] = new Dictionary<string, IReadOnlyList<FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindow>>
                {
                    [queue] = [new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindow(0, 24 * 60)],
                },
            },
            [queue]);
    }

    private sealed class ClockAt(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class SnapshotOf(FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule? held)
        : FlowOS.Modules.Integrations.Application.PowerSchedule.IPowerScheduleSnapshots
    {
        public FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule? Get(string regionId) => held?.RegionId == regionId ? held : null;

        public void Set(FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule schedule) => throw new NotSupportedException();
    }

    private static FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference ShippedCities()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        return FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    private static Action<ServiceCollection> WithPowerOutage(
        FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository places,
        FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule? schedule,
        DateTimeOffset classStart,
        bool flagOn = true) =>
        services =>
        {
            services.AddScoped(_ => places);
            services.AddScoped<FlowOS.Modules.Platform.Application.Places.GetPlacePowerOutageHandler>();
            services.AddSingleton<FlowOS.BuildingBlocks.Domain.Catalogue.ICityReference>(_ => ShippedCities());
            services.AddSingleton(_ => new FlowOS.Modules.Integrations.Application.PowerSchedule.PowerOutageWindowReader(new SnapshotOf(schedule), new ClockAt(classStart)));
            var flags = Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
            flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.IntegrationsPowerSchedule).Returns(flagOn);
            services.AddSingleton(flags);
        };

    private static async Task<EventDetailViewModel?> PowerOutageDetailAsync(
        string? locality, string? queue, bool generator, Func<DateTimeOffset, FlowOS.Modules.Integrations.Application.PowerSchedule.PowerRegionSchedule?> schedule,
        bool flagOn = true, ClassFormat format = ClassFormat.InPerson, bool placeReadFails = false)
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var seeded = SeedSlot(tenantId, slotId, format: format);
        var classStart = seeded.TimeRange!.Value.StartUtc;
        var declaredAt = new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
        var place = FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics.Create(tenantId);
        place.SetPowerOutageQueue(queue, "owner", declaredAt);
        if (generator)
            place.SetAmenities([FlowOS.Modules.Platform.Domain.Places.PlaceAmenity.Plain("power.generator")], [], "owner", declaredAt);
        var places = Substitute.For<FlowOS.Modules.Platform.Application.Places.IPlaceCharacteristicsRepository>();
        if (placeReadFails)
            places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns<Task<FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics?>>(_ => throw new InvalidOperationException("the place read failed"));
        else
            places.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<FlowOS.Modules.Platform.Domain.Places.PlaceCharacteristics?>(place));

        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");
        tenant.ChangeAddress("owner", "Сагайдачного, 12", locality, null, null, declaredAt);

        var client = BuildClient(
            new FakeScheduleSlotRepository(seeded), new FakeClientRepository(),
            new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant), extraServices: WithPowerOutage(places, schedule(classStart), classStart, flagOn));

        return await client.GetAsync(slotId.Value, CancellationToken.None);
    }

    [Fact]
    public async Task GetAsync_AQueueWithAnOutageInsideTheClass_CarriesTheWindowAndTheGenerator()
    {
        var detail = await PowerOutageDetailAsync("Київ", "GPV3.1", generator: true, start => WholeDayOutage("kyiv", "GPV3.1", start));

        Assert.NotNull(detail?.PowerOutage);
        Assert.Equal("00:00–24:00", detail!.PowerOutage!.Windows);
        Assert.True(detail.PowerOutage.HasGenerator);
    }

    [Fact]
    public async Task GetAsync_WithoutAGeneratorDeclared_TheLineDoesNotSayThereIsOne()
    {
        var detail = await PowerOutageDetailAsync("Київ", "GPV3.1", generator: false, start => WholeDayOutage("kyiv", "GPV3.1", start));

        Assert.False(detail!.PowerOutage!.HasGenerator);
    }

    [Fact]
    public async Task GetAsync_APlaceWithNoQueue_HasNoOutageLine()
    {
        Assert.Null((await PowerOutageDetailAsync("Київ", null, generator: true, start => WholeDayOutage("kyiv", "GPV3.1", start)))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_AQueueTheScheduleDoesNotHold_HasNoOutageLine()
    {
        Assert.Null((await PowerOutageDetailAsync("Київ", "GPV9.9", generator: false, start => WholeDayOutage("kyiv", "GPV3.1", start)))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_ACityTheSourceHasNoFileFor_HasNoOutageLine()
    {
        Assert.Null((await PowerOutageDetailAsync("Львів", "GPV3.1", generator: false, start => WholeDayOutage("kyiv", "GPV3.1", start)))!.PowerOutage);
        Assert.Null((await PowerOutageDetailAsync("Київська область", "GPV3.1", generator: false, start => WholeDayOutage("kyiv", "GPV3.1", start)))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_WithNoSnapshotOfTheRegion_HasNoOutageLine()
    {
        Assert.Null((await PowerOutageDetailAsync("Київ", "GPV3.1", generator: false, schedule: _ => null))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_WithTheFlagOff_HasNoOutageLine()
    {
        Assert.Null((await PowerOutageDetailAsync("Київ", "GPV3.1", generator: true, start => WholeDayOutage("kyiv", "GPV3.1", start), flagOn: false))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_AnOnlineClass_HasNoOutageLine_ItHasNoPremises()
    {
        Assert.Null((await PowerOutageDetailAsync("Київ", "GPV3.1", generator: true, start => WholeDayOutage("kyiv", "GPV3.1", start), format: ClassFormat.Online))!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_APlaceReadThatFails_IsNoOutageLine_NotAClassSheetThatWillNotOpen()
    {
        var detail = await PowerOutageDetailAsync("Київ", "GPV3.1", generator: false, start => WholeDayOutage("kyiv", "GPV3.1", start), placeReadFails: true);

        Assert.NotNull(detail);
        Assert.Null(detail!.PowerOutage);
    }

    [Fact]
    public async Task GetAsync_TenantBookingOpen_CarriesGateOpen()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");
        // SetBookingOpensAt not called: no gate at all (IsBookingOpen(now) => true), matching a tenant
        // never opted into the launch gate.

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.True(detail!.IsBookingOpen);
        Assert.Null(detail.BookingOpensAtUtc);
    }

    // #6523 — GetAsync used to throw booking.venue_less_slot_not_yet_bookable for ANY null-tenant slot,
    // even on this pure read, so the owning practitioner's own event dead-ended into a generic error.
    // A venue-less slot is now a valid read: TenantId comes back null, every tenant-scoped field
    // degrades ("not applicable" — no studio, booking closed, no cancellation window), and OwnerActorId
    // carries the SlotOwner.Practitioner id EventDetail.razor needs since InstructorActorId is always
    // null for a venue-less slot (no StudioInstructor row can exist with no tenant, #2719).
    [Fact]
    public async Task GetAsync_VenuelessSlot_ReturnsViewModel_NotThrow()
    {
        var ownerActorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var slot = SeedVenuelessSlot(ownerActorId, slotId, location: "Київ, парк Шевченка");
        var slots = new FakeScheduleSlotRepository(slot);
        var bookings = new FakeBookingRepository { ConfirmedCountForSlot = 3 };
        var ownerProfile = PractitionerProfile.Create(ownerActorId, "Оксана Мельник");

        // ThrowingTenantRepository (the default) proves GetAsync never reaches it for a venue-less slot.
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(),
            practitionerProfileRepository: new FakePractitionerProfileRepository(ownerProfile));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Null(detail!.TenantId);
        Assert.Equal(string.Empty, detail.StudioName);
        Assert.Null(detail.StudioSlug);
        Assert.True(detail.IsBookingOpen);
        Assert.Null(detail.BookingOpensAtUtc);
        // #7475 — the window is the OWNER's even with no studio: the practitioner's, here the default (the fake profile stores none).
        Assert.Equal(TimeSpan.FromHours(FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile.DefaultCancellationWindowHours), detail.CancellationWindow);
        Assert.Equal(ownerActorId.Value, detail.OwnerActorId);
        // #6613 — the participant learns where to go and who they meet: the typed address rides through,
        // and the teacher is the owning practitioner (a venue-less slot has no StudioInstructor row).
        Assert.Equal("Київ, парк Шевченка", detail.Location);
        Assert.Equal("Оксана Мельник", detail.InstructorDisplayName);
        // Cross-tenant BY DESIGN (IBookingRepository.CountConfirmedForSlotsAsync) — the capacity meter
        // reads the real confirmed count even with no tenant to key a per-tenant count on.
        Assert.Equal(3, detail.Booked);
    }

    // #9975, DEC-139 — the page of an event owned by someone hidden everywhere (an account lock) answers «not found»; another person being hidden, or nobody, leaves it as it was; a hiding projection that is not
    // seeded counts every person as hidden. Each case reads the SAME venue-less slot, so «not found» cannot be a slot that was never there.
    [Fact]
    public async Task GetAsync_AnEventOfSomeoneHiddenEverywhere_IsNotFound_AndAnotherPersonBeingHiddenChangesNothing()
    {
        var ownerActorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedVenuelessSlot(ownerActorId, slotId, location: "Київ"));
        var owner = PractitionerProfile.Create(ownerActorId, "Оксана Мельник");

        EventDetailClient ClientHiding(FixedSchedulingHiddenActors hidden) => BuildClient(
            slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            extraServices: s => s.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors>(_ => hidden),
            practitionerProfileRepository: new FakePractitionerProfileRepository(owner));

        Assert.Null(await ClientHiding(FixedSchedulingHiddenActors.Hiding(ownerActorId)).GetAsync(slotId.Value, CancellationToken.None));
        Assert.Null(await ClientHiding(FixedSchedulingHiddenActors.NotSeeded).GetAsync(slotId.Value, CancellationToken.None));
        Assert.NotNull(await ClientHiding(FixedSchedulingHiddenActors.Hiding(new PlatformActorId(Guid.NewGuid()))).GetAsync(slotId.Value, CancellationToken.None));
        Assert.NotNull(await ClientHiding(FixedSchedulingHiddenActors.Hiding()).GetAsync(slotId.Value, CancellationToken.None));
    }

    [Fact]
    public async Task GetAsync_VenuelessSlot_OwnerActorIdNull_WhenViewerIsNotTheOwningPractitioner()
    {
        // A defensive fixture only — SlotOwner.Practitioner is the only owner kind DEC-109 allows for a
        // null-tenant slot, so this asserts OwnerActorId tracks the SEEDED owner, not a stand-in default.
        var ownerActorId = new PlatformActorId(Guid.NewGuid());
        var otherActorId = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var slot = SeedVenuelessSlot(ownerActorId, slotId);
        var slots = new FakeScheduleSlotRepository(slot);

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            practitionerProfileRepository: new FakePractitionerProfileRepository(profile: null));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.NotEqual(otherActorId.Value, detail!.OwnerActorId);
        Assert.Equal(ownerActorId.Value, detail.OwnerActorId);
    }

    // #4801 — the studio link (`/s/{Slug}`) is offered only for an Active tenant with a slug, the same
    // gate `/s/{Slug}` itself would apply.
    [Fact]
    public async Task GetAsync_TenantActive_CarriesStudioSlug()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal("syntez", detail!.StudioSlug);
    }

    // A Suspended tenant is not a page `/s/{Slug}` would render — same gate as the tenant-booking-open
    // check, but this one guards a LINK the detail sheet offers, not a dock key.
    [Fact]
    public async Task GetAsync_TenantSuspended_NoStudioSlug()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");
        tenant.Suspend("system", "suspended for test", DateTimeOffset.UtcNow);

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Null(detail!.StudioSlug);
    }

    // #4801 — the teacher link (`/p/{Slug}`) mirrors GetPublicProfileBySlugQuery's own gate: only a
    // named teacher with an Active PractitionerProfile resolves to a link.
    private static FlowOS.Web.Profile.IPersonAvatarClient NoAvatar()
    {
        var avatar = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatar.GetAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns((string?)null);
        return avatar;
    }

    // #6692 — the teacher's face rides the view model, resolved by the instructor's actor id.
    [Fact]
    public async Task GetAsync_NamedTeacher_CarriesTheTeachersAvatarRef()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Оксана Мельник");
        instructor.LinkActor(instructorActorId);
        var slot = SeedSlot(tenantId, slotId);
        slot.AssignInstructor(instructor.Id);
        var avatar = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatar.GetAsync(instructorActorId, Arg.Any<CancellationToken>()).Returns("avatars/oksana.png");

        var client = BuildClient(new FakeScheduleSlotRepository(slot), new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(Tenant.Create(tenantId, "Syntez", "syntez")),
            instructorRepository: new FakeStudioInstructorRepository(instructor),
            practitionerProfileRepository: new FakePractitionerProfileRepository(null),
            personAvatar: avatar);

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.Equal("avatars/oksana.png", detail!.TeacherAvatarRef);
    }

    [Fact]
    public async Task GetAsync_NamedTeacherWithActiveProfile_CarriesInstructorProfileSlug()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Оксана Мельник");
        instructor.LinkActor(instructorActorId);
        var slot = SeedSlot(tenantId, slotId);
        slot.AssignInstructor(instructor.Id);
        var slots = new FakeScheduleSlotRepository(slot);
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");

        var profile = PractitionerProfile.Create(instructorActorId, "Оксана Мельник");
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Rukhy", DisciplineElement.Wood));
        profile.Activate();

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant),
            instructorRepository: new FakeStudioInstructorRepository(instructor),
            practitionerProfileRepository: new FakePractitionerProfileRepository(profile));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Equal(profile.Slug.Value, detail!.InstructorProfileSlug);
    }

    // A named teacher with no PractitionerProfile at all resolves to no link — plain text, never a
    // dead link (see closed #1897), the same shape a Draft/Suspended/Deleted profile degrades to.
    [Fact]
    public async Task GetAsync_NamedTeacherNoProfile_NoInstructorProfileSlug()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var instructorActorId = new PlatformActorId(Guid.NewGuid());
        var instructor = StudioInstructor.Create(tenantId, "Оксана Мельник");
        instructor.LinkActor(instructorActorId);
        var slot = SeedSlot(tenantId, slotId);
        slot.AssignInstructor(instructor.Id);
        var slots = new FakeScheduleSlotRepository(slot);
        var tenant = Tenant.Create(tenantId, "Syntez", "syntez");

        var client = BuildClient(slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            tenantRepository: new FakeTenantRepository(tenant),
            instructorRepository: new FakeStudioInstructorRepository(instructor),
            practitionerProfileRepository: new FakePractitionerProfileRepository(profile: null));

        var detail = await client.GetAsync(slotId.Value, CancellationToken.None);

        Assert.NotNull(detail);
        Assert.Null(detail!.InstructorProfileSlug);
    }

    // #5569 — the four tests this bug's Definition of Done asks for. `timing` reached RegisterAsync and was
    // read on no line of the method: «Оплатити зараз» and «Оплатити пізніше» both confirmed the booking and
    // returned Booked, and the studio's timing policy was never consulted on this door at all — including
    // `Required`, which the public storefront does enforce. Each of these fails on the pre-fix method,
    // three of them by returning `Booked`.
    [Fact]
    public async Task RegisterAsync_PayNow_UnderRequiredPolicy_BooksAndOwesACheckout()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, priceKopecks: 30_000));
        var bookings = new FakeBookingRepository();

        var client = BuildClient(
            slots, new FakeClientRepository(), bookings, new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required,
            onlineProviderConnected: true);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayNow, CancellationToken.None);

        Assert.Equal(RegisterOutcome.BookedPaymentDue, outcome);
        // The seat IS held — book-then-pay, the same order the public door uses. This asserts the outcome
        // does not come at the cost of the booking.
        Assert.Single(bookings.Added);
    }

    // The half of `Required` that has nothing to do with what the student picked: the policy is the
    // studio's, so it is prepay whatever answer arrives. The booking step withholds «пізніше» under this
    // policy, and this is the guard behind that withheld key — a caller that sends it anyway is still owed
    // a checkout, exactly as `BookingPage.razor` charges under OnlineRequired without asking.
    [Fact]
    public async Task RegisterAsync_PayAfter_UnderRequiredPolicy_StillOwesACheckout()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, priceKopecks: 30_000));

        var client = BuildClient(
            slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required,
            onlineProviderConnected: true);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None);

        Assert.Equal(RegisterOutcome.BookedPaymentDue, outcome);
    }

    // D52-X66b (#12216) — the owner's online-payment limit is used up. Under `Optional` the student may pay on site, so «зараз» no longer owes
    // a checkout; under `Required` there is no on-site way, so the prepayment is still owed and goes through past the limit.
    [Theory]
    [InlineData(FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Optional, RegisterOutcome.Booked)]
    [InlineData(FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required, RegisterOutcome.BookedPaymentDue)]
    public async Task RegisterAsync_PayNow_AtTheOnlineLimit_OnlyAPrepayOnlyClassStillOwesACheckout(
        FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy policy, RegisterOutcome expected)
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();

        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, priceKopecks: 30_000)),
            new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: policy, onlineProviderConnected: true, onlineLimitReached: true);

        Assert.Equal(expected, await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayNow, CancellationToken.None));
    }

    // D52-X66b (#12216) — at the limit an `Optional` class drops its online key, but a checkout already started on the booking is not a new
    // online payment (the quota lets its resume through), so a booking with one keeps «Оплатити»; one with none does not.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task GetBookingPaymentStateAsync_AtTheOnlineLimit_OnOptional_OnlyAStartedCheckoutKeepsItsKey(bool started, bool needsPayment)
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var bookingId = Guid.NewGuid();
        var subjectRef = FlowOS.Web.Payments.BookingPaymentOrderId.For(bookingId);
        var payer = FlowOS.Modules.Payments.Domain.ValueObjects.PaymentClientId.ForCrmClient(Guid.NewGuid());
        var order = FlowOS.Modules.Payments.Domain.Aggregates.Order.Create(
            tenantId, FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner.Studio(tenantId), payer, subjectRef, 30_000, "Yoga",
            new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero));
        FlowOS.Modules.Payments.Domain.Aggregates.Payment[] settlements = started
            ? [FlowOS.Modules.Payments.Domain.Aggregates.Payment.Create(tenantId, order.Id, payer, subjectRef, 30_000, "Yoga",
                provider: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay)]
            : [];

        var orders = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IOrderRepository>();
        orders.FindBySubjectRefAsync(tenantId, subjectRef, Arg.Any<CancellationToken>()).Returns(order);
        var payments = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentRepository>();
        payments.GetByOrderAsync(order.Id, tenantId, Arg.Any<CancellationToken>()).Returns(settlements);
        var policies = Substitute.For<FlowOS.Modules.Payments.Application.Queries.ITenantPaymentPolicyRepository>();
        policies.FindByTenantAsync(tenantId, Arg.Any<CancellationToken>()).Returns((FlowOS.Modules.Payments.Domain.Aggregates.TenantPaymentPolicy?)null);
        var connections = Substitute.For<FlowOS.Modules.Payments.Application.Queries.IPaymentProviderConnectionRepository>();
        connections.GetByOwnerAsync(Arg.Any<FlowOS.Modules.Payments.Domain.ValueObjects.ConnectionOwner>(), Arg.Any<CancellationToken>())
            .Returns(Array.Empty<FlowOS.Modules.Payments.Domain.Aggregates.PaymentProviderConnection>());
        var bookings = Substitute.For<IBookingRepository>();

        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, priceKopecks: 30_000)),
            new FakeClientRepository(), bookings, new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Optional,
            onlineProviderConnected: true, onlineLimitReached: true,
            extraServices: services =>
            {
                services.AddScoped(_ => new FlowOS.Modules.Payments.Application.Queries.GetPaymentStatusByOrderIdQueryHandler(payments, orders));
                services.AddScoped(_ => new FlowOS.Modules.Payments.Application.Queries.GetTenantPaymentSettingsQueryHandler(policies));
                services.AddScoped(_ => connections);
                services.AddScoped(_ => new FlowOS.Modules.Payments.Application.Commands.GenerateOnlineCheckoutHandler(connections, null!, null!));
            });

        var state = await client.GetBookingPaymentStateAsync(slotId.Value, bookingId, CancellationToken.None);

        Assert.NotNull(state);
        Assert.Equal(needsPayment, state.NeedsPayment);
    }

    // Under `Optional` the picker is a real question, so the two answers must diverge — which is the thing
    // that was not true before this fix, on any policy.
    [Fact]
    public async Task RegisterAsync_UnderOptionalPolicy_PayNowOwesACheckout_PayAfterDoesNot()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();

        var payNowSlot = ScheduleSlotId.New();
        var payNowClient = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, payNowSlot, priceKopecks: 30_000)),
            new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Optional,
            onlineProviderConnected: true);

        var payAfterSlot = ScheduleSlotId.New();
        var payAfterClient = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, payAfterSlot, priceKopecks: 30_000)),
            new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Optional,
            onlineProviderConnected: true);

        Assert.Equal(
            RegisterOutcome.BookedPaymentDue,
            await payNowClient.RegisterAsync(payNowSlot.Value, actorId, BookingPayTiming.PayNow, CancellationToken.None));
        Assert.Equal(
            RegisterOutcome.Booked,
            await payAfterClient.RegisterAsync(payAfterSlot.Value, actorId, BookingPayTiming.PayAfter, CancellationToken.None));
    }

    // A studio with the policy set and priced classes but NO connected provider has nothing to charge with,
    // so «Оплатити зараз» must not produce a payment-due outcome the surface would then fail to honour —
    // the same collapse `BookingPaymentFlowResolver` already makes for the public page.
    [Fact]
    public async Task RegisterAsync_PayNow_WithNoConnectedProvider_JustBooks()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId, priceKopecks: 30_000));

        var client = BuildClient(
            slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required,
            onlineProviderConnected: false);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayNow, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
    }

    // A free class charges nobody whatever the policy says, so the flow collapses before any of the above
    // applies. This is also the guard on the fixture the rest of this file uses (an unpriced slot): if it
    // ever started answering BookedPaymentDue, every unrelated test here would go red for the wrong reason.
    [Fact]
    public async Task RegisterAsync_PayNow_OnAFreeClass_JustBooks()
    {
        var actorId = new PlatformActorId(Guid.NewGuid());
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId));

        var client = BuildClient(
            slots, new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            payTimingPolicy: FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Required,
            onlineProviderConnected: true);

        var outcome = await client.RegisterAsync(slotId.Value, actorId, BookingPayTiming.PayNow, CancellationToken.None);

        Assert.Equal(RegisterOutcome.Booked, outcome);
    }

    // D52-X76 / #10828 layer 4 — the viewer's own mark on the class, through the real client and the real handler over a stored occurrence.
    [Fact]
    public async Task GetMyMarkAsync_ReadsOnlyTheViewersOwnPart_AndOnlyInTheClassesOwnTenant()
    {
        var tenantId = TenantId.New();
        var slotId = ScheduleSlotId.New();
        var me = new PlatformActorId(Guid.NewGuid());
        var other = new PlatformActorId(Guid.NewGuid());
        var host = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(new PlatformActorId(Guid.NewGuid()));
        var occurrence = FlowOS.Modules.Attendance.Domain.Entities.ActOccurrence.Open(
            tenantId, new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(slotId.Value), host, new DateTimeOffset(2026, 12, 9, 12, 0, 0, TimeSpan.Zero));
        occurrence.RecordStudentPresent(FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(me), host, FlowOS.Modules.Attendance.Domain.ValueObjects.CommitKind.Booked);
        var occurrences = Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>();
        occurrences.FindBySlotAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId>(), tenantId, Arg.Any<CancellationToken>()).Returns(occurrence);
        var client = BuildClient(
            new FakeScheduleSlotRepository(SeedSlot(tenantId, slotId)), new FakeClientRepository(), new FakeBookingRepository(), new FakeNotificationRepository(),
            extraServices: s => s.AddScoped(_ => new FlowOS.Modules.Attendance.Application.Queries.GetStudentMarkOnSlotQueryHandler(occurrences)));

        Assert.Equal(FlowOS.Modules.Attendance.Application.Queries.StudentMark.Present, await client.GetMyMarkAsync(slotId.Value, me, CancellationToken.None));
        Assert.Equal(FlowOS.Modules.Attendance.Application.Queries.StudentMark.NotYet, await client.GetMyMarkAsync(slotId.Value, other, CancellationToken.None));
        // …and it asked for the class's own tenant, never another one: a stored occurrence of this slot under a different tenant is not read.
        await occurrences.Received().FindBySlotAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId>(), tenantId, Arg.Any<CancellationToken>());
        await occurrences.DidNotReceive().FindBySlotAsync(Arg.Any<FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId>(), Arg.Is<TenantId?>(t => t != tenantId), Arg.Any<CancellationToken>());
    }

    private static ScheduleSlot SeedSlot(
        TenantId tenantId, ScheduleSlotId slotId, int capacity = 10, long? priceKopecks = null,
        ScheduleEventType eventType = ScheduleEventType.Class, ClassFormat format = ClassFormat.InPerson)
    {
        var slot = ScheduleSlot.Create(
            tenantId, "Vinyasa Flow", new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)), capacity, "Vinyasa", format == ClassFormat.Online ? null : HallId.New(),
            priceKopecks: priceKopecks, eventType: eventType, format: format, meetingLink: format == ClassFormat.InPerson ? null : "https://zoom.us/j/123456789?room=main");
        // #4343 — ScheduleSlot.Create starts a slot at Draft; RegisterAsync now reads the real status
        // (SlotStatusIsBookingOpen), so a fixture that stays Draft is refused, correctly, by the very
        // guard this file exists to exercise. Every existing test here assumes a bookable slot.
        slot.OpenBooking();
        SetId(slot, slotId);
        return slot;
    }

    // ScheduleSlot.Create() always mints a fresh Id — reflection sets it to the id this test seeded
    // the repository under, so FindByIdAsync(slotId) actually finds it. Test-only; no production path
    // needs to override an aggregate's identity.
    private static void SetId(ScheduleSlot slot, ScheduleSlotId id)
    {
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, id);
    }

    // #6523 — a venue-less slot (DEC-107/109): no tenant, no hall, SlotOwner.Practitioner(actorId) —
    // the only owner kind a null-tenant slot may carry.
    // #7479 — the booked sheet of a class with no studio: the three reads the page makes for a person who HOLDS a booking used to throw
    // (booking.venue_less_slot_not_yet_bookable) and the page landed on «Не вдалося завантажити заняття».
    private static (EventDetailClient Client, ScheduleSlotId SlotId, PlatformActorId Student, FlowOS.Modules.Booking.Domain.Entities.Booking Booking) VenuelessBookedFixture()
    {
        var owner = new PlatformActorId(Guid.NewGuid());
        var student = new PlatformActorId(Guid.NewGuid());
        var slotId = ScheduleSlotId.New();
        var slots = new FakeScheduleSlotRepository(SeedVenuelessSlot(owner, slotId));
        var start = new DateTimeOffset(2099, 6, 1, 9, 0, 0, TimeSpan.Zero);
        var booking = FlowOS.Modules.Booking.Domain.Entities.Booking.CreateForVenuelessEvent(student,
            new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(slotId.Value), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: start, nowUtc: start.AddDays(-30));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, nowUtc: start.AddDays(-30));
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindByActorSubjectAsync(student, Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Domain.Entities.Booking>>([booking]));
        var client = BuildClient(slots, new FakeClientRepository(), bookings, new FakeNotificationRepository());
        return (client, slotId, student, booking);
    }

    [Fact]
    public async Task GetMyBookingIdAsync_VenuelessSlot_FindsThePersonsOwnBooking()
    {
        var (client, slotId, student, booking) = VenuelessBookedFixture();

        var id = await client.GetMyBookingIdAsync(slotId.Value, student, CancellationToken.None);

        Assert.Equal(booking.Id.Value, id);
    }

    [Fact]
    public async Task GetMyBookingIdAsync_VenuelessSlot_SomeoneElseHoldsNone()
    {
        var (client, slotId, _, _) = VenuelessBookedFixture();

        var id = await client.GetMyBookingIdAsync(slotId.Value, new PlatformActorId(Guid.NewGuid()), CancellationToken.None);

        Assert.Null(id);
    }

    [Fact]
    public async Task GetBookingPaymentStateAsync_VenuelessSlot_DrawsNoPaymentState_AndDoesNotThrow()
    {
        var (client, slotId, _, booking) = VenuelessBookedFixture();

        var state = await client.GetBookingPaymentStateAsync(slotId.Value, booking.Id.Value, CancellationToken.None);

        Assert.Null(state);
    }

    [Fact]
    public async Task IsMyBookingTrialAsync_VenuelessSlot_IsNotATrial_AndDoesNotThrow()
    {
        var (client, slotId, student, booking) = VenuelessBookedFixture();

        var trial = await client.IsMyBookingTrialAsync(slotId.Value, booking.Id.Value, student, CancellationToken.None);

        Assert.Equal((false, false), trial);
    }

    private static ScheduleSlot SeedVenuelessSlot(PlatformActorId ownerActorId, ScheduleSlotId slotId, int capacity = 10, long? priceKopecks = null, string? location = null)
    {
        var slot = ScheduleSlot.Create(
            tenantId: null, "Особисте заняття", new TimeRange(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1)), capacity, "Vinyasa", hallId: null,
            priceKopecks: priceKopecks, location: location ?? "Park", ownedBy: SlotOwner.Practitioner(ownerActorId));
        slot.OpenBooking();
        SetId(slot, slotId);
        return slot;
    }

    // #3139 — EventDetailClient now resolves its handlers/repositories per-operation from an
    // IServiceScopeFactory (ADR-0014) instead of constructor-injecting them, so the test registers the
    // same fakes in a ServiceProvider and hands it the scope factory. The `notifications` repo is not
    // wired into the client (the booking path notifies through the outbox, not directly) — the callers
    // hold it only to assert nothing was added directly.
    private static EventDetailClient BuildClient(
        IScheduleSlotRepository slots,
        IClientRepository clients,
        IBookingRepository bookings,
        INotificationRepository notifications,
        bool bookingOpen = true,
        Action<ServiceCollection>? extraServices = null,
        FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy payTimingPolicy
            = FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy.Off,
        bool onlineProviderConnected = false,
        ITenantRepository? tenantRepository = null,
        bool onlineLimitReached = false,
        IStudioInstructorRepository? instructorRepository = null,
        IPractitionerProfileRepository? practitionerProfileRepository = null,
        FlowOS.Web.Profile.IPersonAvatarClient? personAvatar = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<FlowOS.Modules.Scheduling.Application.Hiding.ISchedulingHiddenActors, AllVisibleSchedulingHiddenActors>();
        services.AddScoped<FlowOS.Web.Profile.IPersonAvatarClient>(_ => personAvatar ?? NoAvatar());
        services.AddScoped<GetEventDetailHandler>(_ =>
            new GetEventDetailHandler(slots, instructorRepository ?? new ThrowingStudioInstructorRepository(), new ThrowingHallRepository()));
        services.AddScoped<IBookingRepository>(_ => bookings);
        // #7480 — the route-by-owner flag is off unless a test opts in through extraServices, so the asked question is false for every slot.
        services.AddScoped(_ => new FlowOS.Web.Booking.ActorSlotBooker(null!, null!, Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>()));
        services.AddScoped<ITenantRepository>(_ => tenantRepository ?? new ThrowingTenantRepository());
        // #4801 — resolved only when the slot names a teacher (GetAsync's own null check), so every
        // existing test above (no InstructorActorId) never reaches this repository at all.
        services.AddScoped<IPractitionerProfileRepository>(_ => practitionerProfileRepository ?? new ThrowingPractitionerProfileRepository());
        services.AddScoped<ITenantStatusQuery>(_ => new FakeTenantStatusQuery(bookingOpen));
        services.AddScoped<ResolveOrCreateLinkedClientHandler>(_ => new ResolveOrCreateLinkedClientHandler(clients));
        services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(_ => new FixedLinkedClientCommandLookup());
        services.AddScoped<CreateBookingHandler>(_ => new CreateBookingHandler(bookings));
        services.AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(Microsoft.Extensions.Logging.Abstractions.NullLogger<>));
        services.AddScoped<ChooseBookingPayAtStudioHandler>(_ => new ChooseBookingPayAtStudioHandler(bookings));
        services.AddScoped<JoinWaitlistHandler>(_ => new JoinWaitlistHandler(new ThrowingWaitlistRepository(), bookings));
        services.AddScoped<IClientRepository>(_ => clients);
        services.AddScoped<CancelBookingHandler>(_ => new CancelBookingHandler(bookings));
        services.AddScoped(_ => BuildMembershipLookup());
        services.AddScoped(_ => BuildTrialEligibilityLookup(bookings, slots));
        // #5569 — RegisterAsync now reads the studio's pay-timing policy and its connections to decide
        // whether the student's «Оплатити зараз» is owed a checkout, so this is no longer optional wiring.
        // The defaults (policy Off, nothing connected) are the arrangement every test written before this
        // issue assumed — no online route at all — so they keep answering Booked.
        services.AddScoped<FlowOS.Web.Payments.IPaymentProviderConnectionsClient>(
            _ => new FakePaymentConnections(payTimingPolicy, onlineProviderConnected, onlineLimitReached));
        // DEC-432 ruling E (#12166) — booking reads no confirmation of the account: any read through UserManager throws.
        services.AddScoped<UserManager<FlowOSUser>>(_ => new ThrowingUserManager());
        // #3675 — deliberately NOT registered by default: OutboxDrainer is unavailable in most of these
        // fake-DI tests (no EF-backed outbox), and RegisterAsync must tolerate that (GetService, not
        // GetRequiredService). Only the test above opts in, with a real EF-InMemory-backed one.
        extraServices?.Invoke(services);

        var provider = services.BuildServiceProvider();
        return new EventDetailClient(provider.GetRequiredService<IServiceScopeFactory>());
    }

    // #3096 — the client holds no memberships here, so the lookup answers null: pay-per-class, which is
    // exactly what these tests have always exercised.
    private static FlowOS.Web.Booking.UsableMembershipLookup BuildMembershipLookup()
    {
        var repository = Substitute.For<FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository>();
        repository
            .GetByClientAsync(
                Arg.Any<TenantId>(),
                Arg.Any<FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId>(),
                Arg.Any<int>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>())
            .Returns(Array.Empty<FlowOS.Modules.Memberships.Domain.Aggregates.Membership>());

        return new FlowOS.Web.Booking.UsableMembershipLookup(
            new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipQueryHandler(
                new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipsQueryHandler(repository)),
            new StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()),
            FixedSlotFormat.Group);
    }

    // #3257 — no trial policy is configured in these tests, so GetTrialClassPolicy answers Disabled and the
    // lookup short-circuits to "not a trial" before any read — exactly the pre-trial booking behaviour.
    private static FlowOS.Web.Booking.TrialEligibilityLookup BuildTrialEligibilityLookup(
        IBookingRepository bookings, IScheduleSlotRepository slots)
    {
        var policies = Substitute.For<FlowOS.Modules.Payments.Application.Queries.ITenantTrialPolicyRepository>();
        policies.FindByTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((FlowOS.Modules.Payments.Domain.Aggregates.TenantTrialPolicy?)null);
        return new FlowOS.Web.Booking.TrialEligibilityLookup(
            new FlowOS.Modules.Payments.Application.Queries.GetTrialClassPolicyQueryHandler(policies),
            bookings, slots,
            new FlowOS.Modules.Attendance.Application.Queries.GetAttendedSlotIdsBySubjectInTenantQueryHandler(
                Substitute.For<FlowOS.Modules.Attendance.Application.Queries.IActOccurrenceRepository>()),
            Substitute.For<FlowOS.Modules.CRM.Application.Queries.IClientRepository>());
    }

    // #5569 — the two reads BookingPaymentFlowResolver needs, and nothing else. Every other member throws:
    // a fixture that quietly answers a question this client is not supposed to ask is how a door acquires a
    // dependency nobody meant it to have.
    private sealed class FakePaymentConnections(
        FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy policy, bool onlineConnected, bool onlineLimitReached = false)
        : FlowOS.Web.Payments.IPaymentProviderConnectionsClient
    {
        // D52-X66b — the owner's online-payment month: 20 of 20 when the limit is reached, otherwise no reading (the flag off).
        public Task<FlowOS.Modules.Payments.Application.Quotas.OnlinePaymentQuotaReading?> GetOnlinePaymentQuotaAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<FlowOS.Modules.Payments.Application.Quotas.OnlinePaymentQuotaReading?>(
                onlineLimitReached ? new(20, 20, new DateTimeOffset(2099, 1, 1, 0, 0, 0, TimeSpan.Zero)) : null);

        public Task<FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy> GetPaymentTimingPolicyAsync(
            Guid tenantId, CancellationToken cancellationToken) => Task.FromResult(policy);

        public Task<IReadOnlyList<FlowOS.Modules.Payments.Application.Queries.PaymentProviderConnectionDto>> GetConnectionsAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, CancellationToken cancellationToken)
        {
            IReadOnlyList<FlowOS.Modules.Payments.Application.Queries.PaymentProviderConnectionDto> connections = onlineConnected
                ?
                [
                    new FlowOS.Modules.Payments.Application.Queries.PaymentProviderConnectionDto(
                        Guid.NewGuid(),
                        FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider.LiqPay.ToString(),
                        "Connected", 1, null, null, Guid.NewGuid(),
                        DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null),
                ]
                : [];
            return Task.FromResult(connections);
        }

        public Task<bool> IsProAsync(FlowOS.Web.Payments.PaymentsSubject subject, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> ConnectAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider provider,
            string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> RotateAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider provider,
            string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> ConnectMonobankTerminalAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> RotateMonobankTerminalAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> UpdatePayoutAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider provider,
            string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> DisconnectAsync(
            FlowOS.Web.Payments.PaymentsSubject subject, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentProvider provider,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> SetPaymentTimingPolicyAsync(
            Guid tenantId, FlowOS.Modules.Payments.Domain.ValueObjects.PaymentTimingPolicy newPolicy, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Modules.Payments.Application.Queries.TrialClassPolicyResult> GetTrialClassPolicyAsync(
            Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<FlowOS.Web.Payments.PaymentsAdminResult> SetTrialClassPolicyAsync(
            Guid tenantId, bool enabled, FlowOS.Modules.Payments.Domain.ValueObjects.TrialPricingMode mode,
            long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class ThrowingUserManager() : UserManager<FlowOSUser>(
        new NullUserStore(), null!, null!, [], [], null!, null!, null!, null!)
    {
        public override Task<FlowOSUser?> FindByIdAsync(string userId)
            => throw new InvalidOperationException("the booking door read the account");
    }

    private sealed class NullUserStore : IUserStore<FlowOSUser>
    {
        public void Dispose() { }
        public Task<string> GetUserIdAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetUserNameAsync(FlowOSUser user, string? userName, CancellationToken ct) => throw new NotSupportedException();
        public Task<string?> GetNormalizedUserNameAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task SetNormalizedUserNameAsync(FlowOSUser user, string? normalizedName, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> CreateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> UpdateAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<IdentityResult> DeleteAsync(FlowOSUser user, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByIdAsync(string userId, CancellationToken ct) => throw new NotSupportedException();
        public Task<FlowOSUser?> FindByNameAsync(string normalizedUserName, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeScheduleSlotRepository(ScheduleSlot seeded) : IScheduleSlotRepository
    {
        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => Task.FromResult(seeded.Id == id && seeded.TenantId == tenantId ? seeded : null);
        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct) => Task.FromResult(seeded.Id == id ? seeded : null);
        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountOnlineByOwnerAsync(SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct, ScheduleSlotId? excludeSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(TenantId tenantId, DateTimeOffset startUtc, DateTimeOffset endUtc, HallId? hallId, StudioInstructorId? instructorId, ScheduleSlotId? excludeSlotId, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ScheduleSlot slot, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingStudioInstructorRepository : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #4801 — GetByIdsAsync is the only member GetEventDetailHandler calls, so the fake answers only that.
    private sealed class FakeStudioInstructorRepository(StudioInstructor seeded) : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StudioInstructor>>(ids.Contains(seeded.Id) ? [seeded] : []);
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingPractitionerProfileRepository : IPractitionerProfileRepository
    {
        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken ct, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #4801 — FindByActorAsync is the only member GetAsync calls; `profile: null` stands in for a teacher
    // who never created a PractitionerProfile at all.
    private sealed class FakePractitionerProfileRepository(PractitionerProfile? profile) : IPractitionerProfileRepository
    {
        public Task<PractitionerProfile?> FindAsync(PractitionerProfileId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult(profile is not null && profile.ActorId == actorId ? profile : null);
        public Task<PractitionerProfile?> FindBySlugAsync(PractitionerSlug slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByDisciplineAsync(string disciplineName, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IReadOnlyList<string>? disciplineNames, string? elementCluster, int skip, int take, CancellationToken ct, IReadOnlyList<PractitionerProfileId>? profileIdAllowList = null, string? nameContains = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<PractitionerProfile>> GetByActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<PublicPractitionerRef>> ListPublicProfilesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(PractitionerProfile profile, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #2534 — GetEventDetailHandler now unconditionally resolves the slot's (required) hall, so this
    // double must answer FindAsync rather than throw; this test suite exercises booking/notification
    // behaviour, not hall resolution, so "hall row not found" (null) is a fine, uninteresting answer.
    // The remaining members stay throwing — the handler never calls them.
    private sealed class ThrowingHallRepository : IHallRepository
    {
        public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken ct) => Task.FromResult<Hall?>(null);
        public Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class ThrowingWaitlistRepository : IWaitlistRepository
    {

        public Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistEntry?> FindPromotedForBookingAsync(TenantId tenantId, BookingBookingId cancelledBookingId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(IReadOnlyCollection<ClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountQueuedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetNextPositionAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class ThrowingTenantRepository : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct) => throw new NotSupportedException();
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(int skip, int take, CancellationToken ct, string? addressLocality = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #3812 — GetAsync's own tenant read (IsBookingOpen/BookingOpensAtUtc), so this surface's gate line
    // and the storefront's cannot state two different dates for the same tenant.
    private sealed class FakeTenantRepository(Tenant tenant) : ITenantRepository
    {
        public Task<Tenant?> FindAsync(TenantId id, CancellationToken ct) => Task.FromResult<Tenant?>(tenant);
        public Task<Tenant?> FindBySlugAsync(string slug, CancellationToken ct) => throw new NotSupportedException();
        public Task<(IReadOnlyList<Tenant> Items, int TotalCount)> ListActiveAsync(int skip, int take, CancellationToken ct, string? addressLocality = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Tenant>> ListActiveWithCoordinatesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Tenant tenant, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    // #3745 — the booking-acceptance gate. Bool-driven, matching every other fake in this file: default
    // true so the pre-#3745 tests above keep exercising the same "gate open" path they always did.
    private sealed class FakeTenantStatusQuery(bool isBookingOpen) : ITenantStatusQuery
    {
        public Task<TenantStatus?> GetStatusAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> IsBookingOpenAsync(TenantId tenantId, DateTimeOffset nowUtc, CancellationToken ct) => Task.FromResult(isBookingOpen);
        public Task<int> GetCancellationWindowHoursAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(4);
    }

    private sealed class FakeClientRepository : IClientRepository
    {
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Client>>([]);

        public List<Client> Added { get; } = [];

        public Task<Client?> FindAsync(CrmClientId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => Task.FromResult<IReadOnlyList<Client>>([]);
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<CrmClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();

        public Task AddAsync(Client client, CancellationToken ct)
        {
            Added.Add(client);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<FlowOS.Modules.CRM.Domain.Aggregates.Client>> GetByLinkedActorAcrossTenantsAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Modules.CRM.Domain.Aggregates.Client>>([]);
    }

    private sealed class FakeBookingRepository : IBookingRepository
    {
        public Task<IReadOnlyList<Booking>> GetBySlotIdsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>([.. Added.Where(b => slotIds.Contains(b.SlotId))]);

        public List<Booking> Added { get; } = [];
        public int ConfirmedCountForSlot { get; set; }
        public int InPersonCountForSlot { get; set; }

        public Task<IReadOnlyDictionary<BookingSlotId, int>> CountConfirmedInPersonForSlotsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(slotIds.ToDictionary(x => x, _ => InPersonCountForSlot));

        public Task<Booking?> FindAsync(BookingId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        // #5159 — the venue-less counterpart, unexercised in this suite.
        public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #7486 — the merge of two clients moves every booking of the retired one; unexercised in this suite.
        public Task<IReadOnlyList<Booking>> FindAllByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #6092, DEC-137 §4 — the account-merge re-point step, unexercised in this suite.
        public Task<IReadOnlyList<Booking>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Booking>>([]);
        public Task<IReadOnlyList<Booking>> GetByClientAsync(TenantId tenantId, BookingClientId clientId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAcrossTenantsAsync(BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountConfirmedByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BookingSlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => Task.FromResult<IReadOnlyList<BookingSlotId>>([]);
        public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject subject, BookingSlotId slotId, CancellationToken ct) => Task.FromResult(false);
        public Task<IReadOnlyDictionary<BookingSlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(slotIds.ToDictionary(s => s, _ => ConfirmedCountForSlot));
        public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => Task.FromResult(ConfirmedCountForSlot);
        public Task<IReadOnlyList<Booking>> GetBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>> GetActiveSlotIdsByClientsAsync(TenantId tenantId, IReadOnlyCollection<BookingClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();

        public Task AddAsync(Booking booking, CancellationToken ct)
        {
            Added.Add(booking);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(SlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken ct) => work(ct);
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        public List<NotificationRequest> Added { get; } = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();

        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct)
        {
            Added.Add(notification);
            return Task.FromResult(true);
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class ThrowingNotificationRepository : INotificationRepository
    {
        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);

        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => throw new InvalidOperationException("Simulated Notifications module outage.");
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) => throw new InvalidOperationException("Simulated Notifications module outage.");
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => throw new NotSupportedException();
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeNotificationPreferenceRepository : INotificationPreferenceRepository
    {
        public Task<NotificationPreference?> FindAsync(TenantId tenantId, string recipientId, string notificationType, NotificationChannel channel, CancellationToken ct) => Task.FromResult<NotificationPreference?>(null);
        public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAsync(TenantId tenantId, string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<NotificationPreference>> GetByRecipientAcrossTenantsAsync(string recipientId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(NotificationPreference preference, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveRangeAsync(IReadOnlyList<NotificationPreference> preferences, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
