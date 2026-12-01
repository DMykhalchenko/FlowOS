using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

/// <summary>
/// #3685 — a guard whose name is the thing it protects.
///
/// A CANCELLED booking cannot be paid for today, and that is true by accident: both places that stop it
/// were written to answer a DIFFERENT question. <c>GetMyBookingIdAsync</c> filters to Confirmed because
/// it means "the viewer's ACTIVE booking", and <c>InitiateBookingPaymentAsync</c>'s check calls itself
/// an OWNERSHIP contract in its own comment (#3657 — it exists so a foreign booking id cannot be turned
/// into a signed checkout). Neither says a word about cancellation; the status half is a side effect.
///
/// That matters because #3684 will touch exactly those two filters — a cancelled booking keeps its order
/// and its Pending payment, and the natural way to expose a payment history for cancelled bookings is to
/// relax "Confirmed". Doing so would re-open "pay for a class you are not in", and **no test written
/// before this one would have gone red**: the ownership assertions still hold, and the payment tests all
/// use confirmed bookings.
///
/// So this asserts the status half BY NAME, at both places, independently. A guard that covered only one
/// would leave the other open while looking green — the failure shape this whole file exists to refuse.
/// </summary>
public sealed class PayPathBookingStatusGuardTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly Guid ActorGuid = Guid.NewGuid();
    private static readonly Guid ClientGuid = Guid.NewGuid();

    // ── Place 1: GetMyBookingIdAsync ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task GetMyBookingId_ForACancelledBooking_ReturnsNull()
    {
        var slotId = Guid.NewGuid();
        var (client, bookings) = Fixture(slotId, cancelled: true);

        Assert.Null(await client.GetMyBookingIdAsync(slotId, new PlatformActorId(ActorGuid), CancellationToken.None));
        Assert.Single(bookings);   // control: the booking exists and belongs to this actor — null is the STATUS, not an empty repository.
    }

    // The control that makes the assertion above mean something: same actor, same slot, same everything
    // except the status. Without it, a fixture that simply never returns a booking would pass.
    [Fact]
    public async Task GetMyBookingId_ForAConfirmedBooking_ReturnsIt()
    {
        var slotId = Guid.NewGuid();
        var (client, bookings) = Fixture(slotId, cancelled: false);

        var id = await client.GetMyBookingIdAsync(slotId, new PlatformActorId(ActorGuid), CancellationToken.None);

        Assert.Equal(bookings[0].Id.Value, id);
    }

    // ── Place 2: InitiateBookingPaymentAsync's own check ────────────────────────────────────────────
    //
    // Asserted independently of place 1, because a caller passes the booking id in: relaxing the filter
    // here alone would let a cancelled id straight through to Payments even while GetMyBookingIdAsync
    // stayed strict.
    //
    // The mechanism is what makes this a real assertion rather than a null-check: every Payments service
    // is registered as a THROWING stub. The status gate runs before any of them is resolved, so a
    // cancelled booking must return null WITHOUT touching Payments — and the moment the gate is
    // weakened, execution reaches the stub and the test fails loudly instead of silently.

    [Fact]
    public async Task InitiateBookingPayment_ForACancelledBooking_StopsBeforeReachingPayments()
    {
        var slotId = Guid.NewGuid();
        var (client, bookings) = Fixture(slotId, cancelled: true);

        var checkout = await client.InitiateBookingPaymentAsync(
            slotId, bookings[0].Id.Value, new PlatformActorId(ActorGuid),
            "https://example.test/callback", "https://example.test/mono-callback", "https://example.test/return", CancellationToken.None);

        Assert.Null(checkout);
    }

    // The positive control for place 2, and the reason the test above cannot pass for the wrong reason:
    // an otherwise identical CONFIRMED booking must get PAST the status gate. It proves that by reaching
    // the throwing Payments stub — so "returns null" and "never got there" are distinguishable, which
    // they would not be if both cases simply returned null.
    [Fact]
    public async Task InitiateBookingPayment_ForAConfirmedBooking_ReachesPayments()
    {
        var slotId = Guid.NewGuid();
        var (client, bookings) = Fixture(slotId, cancelled: false);

        var reached = await Assert.ThrowsAsync<PaymentsReachedSentinel>(() => client.InitiateBookingPaymentAsync(
            slotId, bookings[0].Id.Value, new PlatformActorId(ActorGuid),
            "https://example.test/callback", "https://example.test/mono-callback", "https://example.test/return", CancellationToken.None));

        Assert.NotNull(reached);
    }

    // A foreign booking id is refused too — the ownership half the comment in EventDetailClient actually
    // claims. Kept here beside the status half so a future reader can see they are TWO properties of one
    // check, and that weakening it for one reason silently gives up the other.
    [Fact]
    public async Task InitiateBookingPayment_ForSomeoneElsesBookingId_StopsBeforeReachingPayments()
    {
        var slotId = Guid.NewGuid();
        var (client, _) = Fixture(slotId, cancelled: false);

        var checkout = await client.InitiateBookingPaymentAsync(
            slotId, Guid.NewGuid(), new PlatformActorId(ActorGuid),
            "https://example.test/callback", "https://example.test/mono-callback", "https://example.test/return", CancellationToken.None);

        Assert.Null(checkout);
    }

    // #11737 — the same two properties for a booking made as the actor (a class in a rented hall): no studio client, so the pay path must find it by the actor and refuse
    // a cancelled one or another person's before Payments.
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task InitiateBookingPayment_ForAnActorBooking_ReachesPaymentsOnlyWhileConfirmed(bool cancelled, bool reaches)
    {
        var slotId = Guid.NewGuid();
        var (client, booking) = ActorFixture(slotId, cancelled);
        var pay = () => client.InitiateBookingPaymentAsync(
            slotId, booking.Id.Value, new PlatformActorId(ActorGuid),
            "https://example.test/callback", "https://example.test/mono-callback", "https://example.test/return", CancellationToken.None);

        if (reaches)
            await Assert.ThrowsAsync<PaymentsReachedSentinel>(pay);
        else
            Assert.Null(await pay());
    }

    [Fact]
    public async Task InitiateBookingPayment_ForAnotherActorsBooking_StopsBeforeReachingPayments()
    {
        var slotId = Guid.NewGuid();
        var (client, booking) = ActorFixture(slotId, cancelled: false);

        Assert.Null(await client.InitiateBookingPaymentAsync(
            slotId, booking.Id.Value, new PlatformActorId(Guid.NewGuid()),
            "https://example.test/callback", "https://example.test/mono-callback", "https://example.test/return", CancellationToken.None));
    }

    private static (EventDetailClient Client, Booking Booking) ActorFixture(Guid slotId, bool cancelled)
    {
        var start = new DateTimeOffset(2099, 1, 7, 10, 0, 0, TimeSpan.Zero);
        var slot = ScheduleSlot.Create(
            Tenant, "Hatha", new TimeRange(start, start.AddHours(1)), capacity: 10, discipline: "Hatha", hallId: HallId.New(),
            priceKopecks: 35_000, ownedBy: SlotOwner.Practitioner(PlatformActorId.New()));
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, new ScheduleSlotId(slotId));
        var booking = Booking.CreateForActorOnTenantSlot(
            new PlatformActorId(ActorGuid), Tenant, new BookingSlotId(slotId), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: start.AddDays(-3));
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, start.AddDays(-3));
        if (cancelled)
            booking.Cancel(start.AddDays(-2), start, TimeSpan.FromHours(24), "client_request");

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(new ScheduleSlotId(slotId), Arg.Any<CancellationToken>()).Returns(slot);
        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.FindByActorSubjectAsync(new PlatformActorId(ActorGuid), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyList<Booking>>([booking]));

        var services = new ServiceCollection();
        services.AddScoped(_ => new GetEventDetailHandler(slots, Substitute.For<IStudioInstructorRepository>(), Substitute.For<IHallRepository>()));
        services.AddScoped(_ => Substitute.For<IClientRepository>());
        services.AddScoped(_ => bookingRepo);
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>(_ => throw new PaymentsReachedSentinel());

        return (new EventDetailClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>()), booking);
    }

    // ── Fixture ─────────────────────────────────────────────────────────────────────────────────────

    private static (EventDetailClient Client, List<Booking> Bookings) Fixture(Guid slotId, bool cancelled)
    {
        var slot = ScheduleSlot.Create(
            Tenant, "Vinyasa Flow",
            new TimeRange(DateTimeOffset.UtcNow.AddDays(2), DateTimeOffset.UtcNow.AddDays(2).AddHours(1)),
            capacity: 10, discipline: "Vinyasa", hallId: HallId.New());
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, new ScheduleSlotId(slotId));
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.PriceKopecks))!.SetValue(slot, 35_000L);

        var booking = Booking.Create(
            Tenant, new BookingClientId(ClientGuid), new BookingSlotId(slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: slot.ScheduledRange.StartUtc, nowUtc: DateTimeOffset.UtcNow);

        // Booking.Create starts at Requested, NOT Confirmed — and finding that out is what this guard's
        // own control caught first: before this line, every case in the file passed because nothing was
        // ever confirmed, including the ones asserting a cancelled booking is refused. A guard whose
        // fixture cannot produce the positive state proves nothing about the negative one.
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        if (cancelled)
            booking.Cancel(DateTimeOffset.UtcNow, slot.ScheduledRange.StartUtc, TimeSpan.FromHours(24), "client_request");

        var bookings = new List<Booking> { booking };

        var crmClient = Client.CreateLinked(Tenant, new PlatformActorId(ActorGuid), "student@example.test");
        typeof(Client).GetProperty(nameof(Client.Id))!.SetValue(crmClient, new CrmClientId(ClientGuid));

        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(new ScheduleSlotId(slotId), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);
        slots.FindByIdAsync(new ScheduleSlotId(slotId), Arg.Any<CancellationToken>()).Returns(slot);

        var clients = Substitute.For<IClientRepository>();
        clients.FindByLinkedActorAsync(Arg.Any<TenantId>(), new PlatformActorId(ActorGuid), Arg.Any<CancellationToken>())
            .Returns(crmClient);

        var bookingRepo = Substitute.For<IBookingRepository>();
        bookingRepo.GetByClientAsync(Arg.Any<TenantId>(), Arg.Any<BookingClientId>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(bookings);

        var services = new ServiceCollection();
        services.AddScoped(_ => new GetEventDetailHandler(
            slots, Substitute.For<IStudioInstructorRepository>(), Substitute.For<IHallRepository>()));
        services.AddScoped(_ => clients);
        services.AddScoped(_ => bookingRepo);

        // The first Payments collaborator the pay path resolves, registered to THROW. The booking-status
        // gate runs before it, so reaching it is proof the gate let something through — which is exactly
        // what the confirmed control asserts and what the cancelled case must not do.
        services.AddScoped<GetPaymentStatusByOrderIdQueryHandler>(_ => throw new PaymentsReachedSentinel());

        var provider = services.BuildServiceProvider();
        return (new EventDetailClient(provider.GetRequiredService<IServiceScopeFactory>()), bookings);
    }

    // A sentinel, not an error: it exists so "the gate stopped it" and "the gate let it through" are
    // distinguishable outcomes rather than two flavours of null.
    public sealed class PaymentsReachedSentinel : Exception
    {
        public PaymentsReachedSentinel()
            : base("The pay path resolved a Payments service — the booking-status gate did not stop it (#3685).") { }

        public PaymentsReachedSentinel(string message) : base(message) { }

        public PaymentsReachedSentinel(string message, Exception innerException) : base(message, innerException) { }
    }
}
