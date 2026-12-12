using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Web.Telegram;
using NSubstitute;
using Xunit;
using CrmClient = FlowOS.Modules.CRM.Domain.Aggregates.Client;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3086 — the Telegram cancel path's window-closed branch matched a string NOTHING throws
// ("booking.cancellation_window_closed"), while Booking.Cancel throws
// "booking.cancellation_window_expired". The specific branch was dead, so the #2708 generic catch
// answered every window-closed cancel with Refused — the user was told the request was refused, never
// why. This test drives the REAL adapter (not the handler, which #3086's sibling test stubs the port on)
// so it exercises the actual catch filter: revert the fix and it goes red with Refused.
public sealed class TelegramBookingAdapterTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    // The bound person's own client in this studio: a booking is cancelled only when its subject is this client or the person (#12635).
    private readonly CrmClient _own = CrmClient.Create(Tenant, "Ніна", "Клієнт", "nina@example.com", gdprConsentGiven: true);

    private IClientRepository Clients()
    {
        var clients = Substitute.For<IClientRepository>();
        clients.FindByLinkedActorAsync(Tenant, Actor, Arg.Any<CancellationToken>()).Returns(_own);
        return clients;
    }

    [Fact]
    public async Task CancelBooking_AClassThatHasBegun_ReportsTheSpecificRefusal_NotGeneric()
    {
        var bookingId = Guid.NewGuid();

        // A booking whose class has already begun (start = now): with the adapter's 24h cancellation
        // window, the deadline (start − 24h) is in the past, so Booking.Cancel refuses with
        // class_already_started — the one refusal DEC-274 item 2 (#7474) leaves on time.
        var booking = Booking.Create(
            Tenant,
            new BookingClientId(_own.Id.Value),
            new BookingSlotId(Guid.NewGuid()),
            tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow,
            nowUtc: DateTimeOffset.UtcNow.AddHours(-1));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(booking);

        // No slot on file → the adapter falls back to classStartUtc = now, which is itself past-deadline
        // for any positive window. The substitute returns null by default.
        var slotRepo = Substitute.For<IScheduleSlotRepository>();

        // #5621 — the window is now asked of the studio's own setting rather than a shared constant;
        // 24h keeps this test's own boundary (see the comment above) unchanged.
        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(24);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!,
            cancelBooking: new CancelBookingHandler(bookingRepo),
            getClientBookings: null!,
            bookingRepository: bookingRepo,
            slotRepository: slotRepo,
            clients: Clients(),
            resolveClient: null!,
            isSlotInstructor: null!,
            users: null!,
            students: null!,
            practitioners: null!,
            usableMembership: null!,
            tenantStatus: tenantStatus,
            checkout: null!,
            configuration: null!,
            actorBooker: null!,
            trials: null!,
            waitlist: null!,
            acceptPromotion: null!,
            clock: TimeProvider.System);

        var result = await adapter.CancelBookingAsync(Tenant, Actor, bookingId, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.ClassStarted, result.Outcome);
    }

    // DEC-274 item 2 (#7474) — past the window but before the class begins, the cancellation goes through and
    // says the payment is kept. The window is made huge against a far-future start so "past the window" holds
    // without reading the wall clock.
    [Fact]
    public async Task CancelBooking_AfterTheWindowBeforeTheStart_IsCancelledWithoutRefund()
    {
        var farStart = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var booking = Booking.Create(
            Tenant,
            new BookingClientId(_own.Id.Value),
            new BookingSlotId(Guid.NewGuid()),
            tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: farStart,
            nowUtc: new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(booking);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ScheduleSlot.Create(Tenant, "Morning Yoga", new TimeRange(farStart, farStart.AddHours(1)), 10, "Hatha", HallId.New()));

        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(700_000);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!,
            cancelBooking: new CancelBookingHandler(bookingRepo),
            getClientBookings: null!,
            bookingRepository: bookingRepo,
            slotRepository: slotRepo,
            clients: Clients(),
            resolveClient: null!,
            isSlotInstructor: null!,
            users: null!,
            students: null!,
            practitioners: null!,
            usableMembership: null!,
            tenantStatus: tenantStatus,
            checkout: null!,
            configuration: null!,
            actorBooker: null!,
            trials: null!,
            waitlist: null!,
            acceptPromotion: null!,
            clock: TimeProvider.System);

        var result = await adapter.CancelBookingAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.CancelledWithoutRefund, result.Outcome);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.True(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }

    // D52-X70: far before the window, so only the late move keeps the payment.
    [Fact]
    public async Task CancelBooking_OfABookingMovedAfterTheDeadline_NamesTheMove()
    {
        var farStart = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var booking = Booking.Create(
            Tenant,
            new BookingClientId(_own.Id.Value),
            new BookingSlotId(Guid.NewGuid()),
            tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: farStart,
            nowUtc: new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero),
            movedAfterCancellationDeadline: true);

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(booking);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        slotRepo.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(ScheduleSlot.Create(Tenant, "Morning Yoga", new TimeRange(farStart, farStart.AddHours(1)), 10, "Hatha", HallId.New()));

        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(24);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!,
            cancelBooking: new CancelBookingHandler(bookingRepo),
            getClientBookings: null!,
            bookingRepository: bookingRepo,
            slotRepository: slotRepo,
            clients: Clients(),
            resolveClient: null!,
            isSlotInstructor: null!,
            users: null!,
            students: null!,
            practitioners: null!,
            usableMembership: null!,
            tenantStatus: tenantStatus,
            checkout: null!,
            configuration: null!,
            actorBooker: null!,
            trials: null!,
            waitlist: null!,
            acceptPromotion: null!,
            clock: TimeProvider.System);

        var result = await adapter.CancelBookingAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.CancelledMovedLate, result.Outcome);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        Assert.True(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }

    // #12635 — a callback's booking id is the sender's to choose: another person's booking in the same studio is answered as missing and stays booked.
    [Fact]
    public async Task CancelBooking_OfAnotherClientsBooking_IsNotFound_AndTheBookingStands()
    {
        var farStart = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var foreign = Booking.Create(
            Tenant,
            new BookingClientId(Guid.NewGuid()),
            new BookingSlotId(Guid.NewGuid()),
            tenantSuspended: false,
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: farStart,
            nowUtc: new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));

        var result = await AdapterOver(foreign).CancelBookingAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.NotFound, result.Outcome);
        Assert.NotEqual(BookingStatus.Cancelled, foreign.Status);
    }

    [Fact]
    public async Task CancelBooking_OfAnotherPersonsActorBooking_IsNotFound_AndTheBookingStands()
    {
        var farStart = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var foreign = Booking.CreateForVenuelessEvent(
            new PlatformActorId(Guid.NewGuid()), new BookingSlotId(Guid.NewGuid()),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: farStart, nowUtc: new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));

        var result = await AdapterOver(foreign).CancelBookingAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.NotFound, result.Outcome);
        Assert.NotEqual(BookingStatus.Cancelled, foreign.Status);
    }

    [Fact]
    public async Task CancelBooking_OfThePersonsOwnActorBooking_IsCancelled()
    {
        var farStart = new DateTimeOffset(2099, 1, 1, 10, 0, 0, TimeSpan.Zero);
        var own = Booking.CreateForVenuelessEvent(
            Actor, new BookingSlotId(Guid.NewGuid()),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: farStart, nowUtc: new DateTimeOffset(2026, 10, 1, 9, 0, 0, TimeSpan.Zero));

        var result = await AdapterOver(own, farStart).CancelBookingAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.Cancelled, result.Outcome);
        Assert.Equal(BookingStatus.Cancelled, own.Status);
    }

    private TelegramBookingAdapter AdapterOver(Booking booking, DateTimeOffset? slotStart = null)
    {
        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindAsync(Arg.Any<BookingId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(booking);

        var slotRepo = Substitute.For<IScheduleSlotRepository>();
        if (slotStart is { } start)
        {
            slotRepo.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
                .Returns(ScheduleSlot.Create(Tenant, "Morning Yoga", new TimeRange(start, start.AddHours(1)), 10, "Hatha", HallId.New()));
        }

        var tenantStatus = Substitute.For<ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(24);

        return new TelegramBookingAdapter(
            createBooking: null!,
            cancelBooking: new CancelBookingHandler(bookingRepo),
            getClientBookings: null!,
            bookingRepository: bookingRepo,
            slotRepository: slotRepo,
            clients: Clients(),
            resolveClient: null!,
            isSlotInstructor: null!,
            users: null!,
            students: null!,
            practitioners: null!,
            usableMembership: null!,
            tenantStatus: tenantStatus,
            checkout: null!,
            configuration: null!,
            actorBooker: null!,
            trials: null!,
            waitlist: null!,
            acceptPromotion: null!,
            clock: TimeProvider.System);
    }

    // DEC-338 (#7627) — «Взяти місце»: the entry id is callback data, so only the bound person's own promoted entry is accepted.
    private (TelegramBookingAdapter Adapter, WaitlistEntry Entry, IWaitlistRepository Repo) APromotedEntry(
        BookingSubject subject, TimeSpan adapterOffset = default)
    {
        var now = new DateTimeOffset(2026, 12, 14, 9, 0, 0, TimeSpan.Zero);
        var entry = WaitlistEntry.Join(
            Tenant, subject, new BookingSlotId(Guid.NewGuid()), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: now.AddDays(3), nowUtc: now,
            bookerHasActiveBooking: false);
        entry.TryPromote(true, new BookingId(Guid.NewGuid()), now.AddDays(3), now);

        var repo = Substitute.For<IWaitlistRepository>();
        repo.FindAsync(entry.Id, Tenant, Arg.Any<CancellationToken>()).Returns(entry);
        var clock = new FixedClock(now + adapterOffset);

        var adapter = new TelegramBookingAdapter(
            createBooking: null!, cancelBooking: null!, getClientBookings: null!, bookingRepository: null!, slotRepository: null!,
            clients: Clients(), resolveClient: null!, isSlotInstructor: null!, users: null!, students: null!, practitioners: null!,
            usableMembership: null!, tenantStatus: null!, checkout: null!, configuration: null!, actorBooker: null!, trials: null!,
            waitlist: repo, acceptPromotion: new AcceptWaitlistPromotionHandler(repo), clock: clock);
        return (adapter, entry, repo);
    }

    [Fact]
    public async Task AcceptPromotion_TheBoundPersonsOwnPromotedEntry_IsAccepted()
    {
        var (adapter, entry, _) = APromotedEntry(BookingSubject.OfClient(new BookingClientId(_own.Id.Value)));

        var result = await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.PromotionAccepted, result.Outcome);
        Assert.Equal(WaitlistStatus.Accepted, entry.Status);
    }

    [Fact]
    public async Task AcceptPromotion_AnActorSubject_IsAcceptedForThatActor()
    {
        var (adapter, entry, _) = APromotedEntry(new BookingSubject(BookingSubjectKind.PlatformActor, Actor.Value));

        var result = await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.PromotionAccepted, result.Outcome);
    }

    [Fact]
    public async Task AcceptPromotion_SomeoneElsesEntry_AnswersNotFound_AndChangesNothing()
    {
        var (adapter, entry, _) = APromotedEntry(BookingSubject.OfClient(new BookingClientId(Guid.NewGuid())));

        var result = await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.NotFound, result.Outcome);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
    }

    [Fact]
    public async Task AcceptPromotion_AMissingEntry_AnswersNotFound()
    {
        var (adapter, _, _) = APromotedEntry(BookingSubject.OfClient(new BookingClientId(_own.Id.Value)));

        var result = await adapter.AcceptPromotionAsync(Tenant, Actor, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task AcceptPromotion_AfterTheOfferRanOut_IsGone_AndTheEntryStaysPromoted()
    {
        var (adapter, entry, _) = APromotedEntry(BookingSubject.OfClient(new BookingClientId(_own.Id.Value)), TimeSpan.FromDays(2));

        var result = await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.PromotionGone, result.Outcome);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
    }

    [Fact]
    public async Task AcceptPromotion_TwiceInARow_SecondIsGone()
    {
        var (adapter, entry, _) = APromotedEntry(BookingSubject.OfClient(new BookingClientId(_own.Id.Value)));

        await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);
        var second = await adapter.AcceptPromotionAsync(Tenant, Actor, entry.Id.Value, CancellationToken.None);

        Assert.Equal(TelegramBookingOutcome.PromotionGone, second.Outcome);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
