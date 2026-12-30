using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using PaymentsOrderCreated = FlowOS.Modules.Payments.Domain.Events.OrderCreated;
using Booking = FlowOS.Modules.Booking.Domain.Entities.Booking;
using IBookingRepository = FlowOS.Modules.Booking.Application.Queries.IBookingRepository;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #3478 — an order is what is OWED, so it must exist from the moment the obligation arises. Before this
// handler every EnsureAsync call came from a payment-initiating command, so a booking nobody had tried to
// pay for had no order at all and no money view could name the debt.
//
// The payload is produced by SERIALIZING THE REAL BookingConfirmed EVENT, never by hand-writing the JSON
// this handler happens to expect. A fixture shaped to its own decoder proves nothing: it would stay green
// through a rename or a re-shaped value object that breaks the live drain.
public sealed class OrderOnBookingConfirmedHandlerTests
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly Guid _bookingId = Guid.NewGuid();
    private readonly Guid _slotId = Guid.NewGuid();
    private readonly Guid _clientId = Guid.NewGuid();

    // #5255 — a venue-less (platform-actor-subject) booking carries no TenantId at all. Before the guard
    // this handler added, the local payload record deserialized the JSON-null TenantId into a
    // non-nullable GuidValue with no runtime check, and `new TenantId(payload.TenantId.Value)`
    // null-reference-crashed — which, via OutboxDrainer's one-try-per-message shape, also blocked every
    // OTHER subscriber of BookingConfirmed (including #5160's Relationships handler) from ever running.
    [Fact]
    public async Task VenuelessBookingConfirmed_SkipsWithoutThrowing_NoOrderProvisioned()
    {
        var orders = OrderRepository();

        await Handler(orders, slot: null).HandleAsync(VenuelessMessage(), CancellationToken.None);

        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
        await orders.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private OutboxMessage VenuelessMessage() =>
        OutboxMessage.For(
            tenantId: null,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                TenantIdOrNull: null,
                new BookingId(_bookingId),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(PlatformActorId.New()),
                new BookingSlotId(_slotId),
                MembershipId: null,
                IsTrial: false,
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);

    // #7480 — a practitioner's class in a studio's hall: the booking carries the hall's tenant AND the student's own actor, with no
    // studio Client. It owes the class price to the slot's OWNER (the practitioner), the payer is the student's actor, no CRM client is
    // looked up, and the studio's payment-deadline policy is not applied to a class the studio does not sell. The payload is the REAL
    // event a rented-hall booking raises.
    [Fact]
    public async Task RentedHallBooking_OwesTheSlotOwner_ByTheStudentsActor_WithNoClientLookup()
    {
        var orders = OrderRepository();
        var practitioner = PlatformActorId.New();
        var student = PlatformActorId.New();
        var clients = Substitute.For<IClientRepository>();
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(PricedSlot(25000, SlotOwner.Practitioner(practitioner)));
        var paymentPolicies = Substitute.For<ITenantPaymentPolicyRepository>();
        paymentPolicies.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>())
            .Returns(TenantPaymentPolicy.Create(_tenant, PaymentTimingPolicy.Required, new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        var handler = new OrderOnBookingConfirmedHandler(
            orders, new OrderProvisioner(orders), Couponed(orders), slots, new PaymentPayerResolver(clients),
            Substitute.For<ITenantTrialPolicyRepository>(), paymentPolicies, Substitute.For<IPractitionerPaymentPolicyRepository>(), clients,
            Substitute.For<IBookingRepository>(), NoPayments(),
            NullLogger<OrderOnBookingConfirmedHandler>.Instance);
        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                _tenant, new BookingId(_bookingId),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(student),
                new BookingSlotId(_slotId), MembershipId: null, IsTrial: false, new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero))),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await handler.HandleAsync(message, CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(25000, order.AmountDueKopecks);
        Assert.Equal(ConnectionOwner.Practitioner(practitioner), order.Payee);
        Assert.Equal(PaymentClientKind.PlatformActor, order.ClientId.Kind);
        Assert.Equal(student.Value, order.ClientId.Value);
        Assert.Null(order.PayByUtc);
        await clients.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task PricedBooking_ProvisionsAnOrderForWhatTheClassCosts()
    {
        var orders = OrderRepository();
        var handler = Handler(orders, PricedSlot(25000));

        await handler.HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(25000, order.AmountDueKopecks);
        Assert.Equal(BookingPaymentOrderId.For(_bookingId), order.CurrentSubjectRef);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #9172 — the handler races the guest's own invoice for the same booking: it takes the subject lock before looking for the order.
    [Fact]
    public async Task PricedBooking_TakesTheSubjectLock_BeforeLookingForTheOrder()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None);

        var subject = BookingPaymentOrderId.For(_bookingId);
        Received.InOrder(() =>
        {
            orders.LockSubjectAsync(_tenant, subject, Arg.Any<CancellationToken>());
            orders.FindBySubjectRefAsync(_tenant, subject, Arg.Any<CancellationToken>());
            // #8074 — the coupon is looked for between the two: the lock is re-entrant, and the provisioner's own pair stays its guard.
            orders.LockSubjectAsync(_tenant, subject, Arg.Any<CancellationToken>());
            orders.FindBySubjectRefAsync(_tenant, subject, Arg.Any<CancellationToken>());
            orders.SaveChangesAsync(Arg.Any<CancellationToken>());
        });
        await orders.DidNotReceive().AbandonUnitOfWorkAsync();
    }

    // #9172 — one drain batch shares this scope: a failed save abandons the unit (lock released, the unsaved order dropped) before the
    // failure reaches the drainer, so the next message's handler neither waits on the lock nor writes this order outside it.
    [Fact]
    public async Task AFailedSave_AbandonsTheUnitOfWork_AndStillFails()
    {
        var orders = OrderRepository();
        orders.SaveChangesAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new InvalidOperationException("save failed")));

        await Assert.ThrowsAsync<InvalidOperationException>(() => Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None));

        await orders.Received(1).AbandonUnitOfWorkAsync();
    }

    // #3656 — a membership already paid for this visit, once, when it was bought, so this booking owes
    // ZERO — but zero is not the same as NO ORDER AT ALL. A tombstone order must exist, or a later caller
    // (GenerateLiqPayCheckoutHandler, a monobank invoice) that finds no row under this subject ref will
    // provision a brand-new one at whatever price it is given, inventing the exact debt this test exists to
    // rule out.
    [Fact]
    public async Task MembershipCoveredBooking_GetsAZeroDebtOrder_NotNoOrderAtAll()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(membershipId: Guid.NewGuid()), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #12666 — a student who booked a teacher's class in a rented hall on the teacher's own abonement owes nothing: the order is the zero-debt tombstone, not the class
    // price (a booking WITHOUT the abonement still owes it — RentedHallBooking_OwesTheSlotOwner_… above). The payload is the real event the booking raises.
    [Fact]
    public async Task ARentedHallBooking_OnTheTeachersAbonement_GetsAZeroDebtOrder()
    {
        var orders = OrderRepository();
        var practitioner = PlatformActorId.New();
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(PricedSlot(25000, SlotOwner.Practitioner(practitioner)));
        var clients = Substitute.For<IClientRepository>();
        var handler = new OrderOnBookingConfirmedHandler(
            orders, new OrderProvisioner(orders), Couponed(orders), slots, new PaymentPayerResolver(clients),
            Substitute.For<ITenantTrialPolicyRepository>(), Substitute.For<ITenantPaymentPolicyRepository>(), Substitute.For<IPractitionerPaymentPolicyRepository>(), clients,
            Substitute.For<IBookingRepository>(), NoPayments(),
            NullLogger<OrderOnBookingConfirmedHandler>.Instance);
        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                _tenant, new BookingId(_bookingId),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(PlatformActorId.New()),
                new BookingSlotId(_slotId), MembershipId: null, IsTrial: false, new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero),
                TeacherMembershipId: Guid.NewGuid())),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await handler.HandleAsync(message, CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    // #9902 — a signed-in door resolves the membership AND the trial independently, so a newcomer who holds a membership reaches this handler with
    // MembershipId set and IsDiscountedTrial set. The membership covers the visit, so the booking owes ZERO: only a booking with no membership may owe
    // the discounted price. The control is the same booking without the membership, which MUST still owe 15000 — else the fix would pass by never billing.
    [Fact]
    public async Task MembershipCoveredBooking_ThatAlsoClaimedADiscountedTrial_StillOwesZero()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(35000), trialPolicies: trialPolicies)
            .HandleAsync(Message(membershipId: Guid.NewGuid(), isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    [Fact]
    public async Task DiscountedTrialBooking_WithoutAMembership_StillOwesTheDiscountedPrice()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(35000), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        Assert.Equal(15000, Captured(orders).AmountDueKopecks);
    }

    // #3674 — a free trial owes nothing either, and the two commented guards above this handler (membership,
    // zero price) said nothing about it: IsTrial was not even in the event, so a trial on a priced class
    // passed both and got billed the slot's full price. The control is the same class, same price, without
    // the trial marker — a NONZERO order MUST still be provisioned there, or a fix that made order creation
    // silently stop altogether would pass this test for the wrong reason. #3656 tightened "owes nothing" from
    // "no order row" to "a zero-debt order row" — see MembershipCoveredBooking_GetsAZeroDebtOrder_NotNoOrderAtAll
    // for why the row itself matters.
    [Fact]
    public async Task TrialBooking_OnAPricedSlot_GetsAZeroDebtOrder_NotNoOrderAtAll()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(35000)).HandleAsync(Message(isTrial: true), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task NonTrialBooking_OnTheSamePricedSlot_StillProvisionsAnOrder()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(35000)).HandleAsync(Message(isTrial: false), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(35000, order.AmountDueKopecks);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #3643 (Feature B) — the exact trap the issue's review comments warned about: IsTrial alone must not
    // mean "owes nothing" once Discounted exists, or this handler would silently stop billing the
    // discounted price. The Free-mode trial in the SAME run is the control: it must still get the zero-debt
    // tombstone, so this test would fail for the wrong reason if the fix over-corrected and started billing
    // every trial.
    [Fact]
    public async Task DiscountedTrialBooking_OnAPricedSlot_ProvisionsAnOrderForTheDiscountedPrice()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(35000), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(15000, order.AmountDueKopecks);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #9042 — the studio's fixed first-class price never exceeds the class it discounts.
    [Fact]
    public async Task DiscountedTrialBooking_OnAClassCheaperThanTheDiscountedPrice_IsBilledAtTheClassPrice()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(10000), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        Assert.Equal(10000, Captured(orders).AmountDueKopecks);
    }

    [Fact]
    public async Task FreeTrialBooking_InTheSameRun_StillGetsAZeroDebtOrder()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(35000), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: false), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    // #7424 (DEC-250 D21-K2) — a class that offers its first class at a percent off owes the class price less that percent, to the kopeck,
    // whatever the studio's own policy says (off here, and a fixed price that would give a different number in the next test).
    [Fact]
    public async Task DiscountedTrialBooking_OnASlotThatOffersAPercent_OwesTheClassPriceLessThePercent_WithTheStudioPolicyOff()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: false, TrialPricingMode.Free, discountedPriceKopecks: null);

        await Handler(orders, Offering(PricedSlot(33335), TrialOffer.OfPercent(30)), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        Assert.Equal(23335, Captured(orders).AmountDueKopecks);
    }

    [Fact]
    public async Task DiscountedTrialBooking_OnASlotThatOffersAPercent_IsNotPricedByTheStudiosFixedPrice()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, Offering(PricedSlot(50000), TrialOffer.OfPercent(50)), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        Assert.Equal(25000, Captured(orders).AmountDueKopecks);
    }

    [Fact]
    public async Task FreeTrialBooking_OnASlotThatOffersAFreeClass_OwesZero()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: true, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, Offering(PricedSlot(50000), TrialOffer.Free), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: false), CancellationToken.None);

        Assert.Equal(0, Captured(orders).AmountDueKopecks);
    }

    [Fact]
    public async Task NonTrialBooking_OnASlotThatOffersAPercent_OwesTheFullPrice()
    {
        var orders = OrderRepository();

        await Handler(orders, Offering(PricedSlot(50000), TrialOffer.OfPercent(50)))
            .HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(50000, Captured(orders).AmountDueKopecks);
    }

    private static ScheduleSlot? Offering(ScheduleSlot? slot, TrialOffer offer)
    {
        slot!.SetPaymentTerms(PaymentTerms.Create(PaymentTiming.Prepay, offer), hasBookings: false);
        return slot;
    }

    // A policy edited (repriced, disabled, or switched back to Free) between the claim and this drain must
    // not invent an amount — the handler falls through to the zero-debt default rather than throwing or
    // guessing, since an outbox handler exception over a policy-edit race would jam retries, not surface a
    // code defect.
    [Fact]
    public async Task DiscountedTrialBooking_WhenThePolicyNoLongerAppliesAtDrainTime_FallsThroughToAZeroDebtOrder()
    {
        var orders = OrderRepository();
        var trialPolicies = TrialPolicyRepository(enabled: false, TrialPricingMode.Discounted, discountedPriceKopecks: 15000);

        await Handler(orders, PricedSlot(35000), trialPolicies: trialPolicies)
            .HandleAsync(Message(isTrial: true, isDiscountedTrial: true), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0L)]
    public async Task UnpricedOrFreeClass_GetsAZeroDebtOrder_NotNoOrderAtAll(long? priceKopecks)
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(priceKopecks)).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(0, order.AmountDueKopecks);
        Assert.True(order.IsSettled([]));
    }

    // Outbox delivery is at-least-once, so this handler WILL see the same confirmation twice. A replay
    // must not write a second debt, and must not restate the first one — the amount was fixed when the
    // obligation arose, and a later price edit is not a correction to what someone already owes.
    [Fact]
    public async Task Replay_LeavesTheExistingOrderExactlyAsItStands()
    {
        var existing = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId), BookingPaymentOrderId.For(_bookingId),
            25000, "Ранкова практика", DateTimeOffset.UtcNow);

        var orders = OrderRepository();
        orders.FindBySubjectRefAsync(_tenant, BookingPaymentOrderId.For(_bookingId), Arg.Any<CancellationToken>())
            .Returns(existing);

        // The class has since been repriced — the replay must not carry the new number onto the old debt.
        await Handler(orders, PricedSlot(40000)).HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(25000, existing.AmountDueKopecks);
        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
    }

    // The order and any settlement against it must be filed under the SAME person. The host-added
    // settlement path (#3416) bills the claimed platform actor when the CRM client has one, so this does.
    [Fact]
    public async Task ClientWithAPlatformIdentity_IsBilledAsThatActor()
    {
        var actorId = Guid.NewGuid();
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), LinkedClient(actorId)).HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(actorId, Captured(orders).ClientId.Value);
    }

    [Fact]
    public async Task UnlinkedWalkIn_IsBilledUnderTheirCrmId()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(_clientId, Captured(orders).ClientId.Value);
    }

    // #5255 / DEC-119 — a venue-less booking's event serializes TenantId and ClientId as JSON null, and
    // the handler used to dereference both. The NullReferenceException did not stop at this handler:
    // OutboxDrainer wraps every subscriber of one message in a single try/catch, so the crash denied the
    // message to every OTHER BookingConfirmed consumer too and, after MaxAttempts, poisoned it forever.
    // There is no studio to bill here, so the correct behaviour is to provision nothing and return.
    //
    // Not a duplicate of VenuelessBookingConfirmed_SkipsWithoutThrowing_NoOrderProvisioned above: that
    // one has no slot at all, this one has a PRICED slot, so it is the case where the handler has
    // something to bill for and must still decline for want of a tenant. #5265 — the two arrived in
    // separate PRs that each also added a private VenuelessMessage() helper, and git merged both
    // copies into a class that no longer compiled; they now share the one helper at the top.
    [Fact]
    public async Task VenuelessBooking_ProvisionsNothing_AndDoesNotThrow()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(VenuelessMessage(), CancellationToken.None);

        await orders.DidNotReceive().AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());
        await orders.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    private OutboxMessage Message(Guid? membershipId = null, bool isTrial = false, bool isDiscountedTrial = false) =>
        OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                _tenant,
                new BookingId(_bookingId),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfClient(new BookingClientId(_clientId)),
                new BookingSlotId(_slotId),
                membershipId,
                isTrial,
                DateTimeOffset.UtcNow,
                isDiscountedTrial)),
            DateTimeOffset.UtcNow);

    private OrderOnBookingConfirmedHandler Handler(
        IOrderRepository orders, ScheduleSlot? slot, Client? client = null, ITenantTrialPolicyRepository? trialPolicies = null,
        PaymentTimingPolicy? timingPolicy = null, IPractitionerPaymentPolicyRepository? teacherPolicies = null,
        IBookingRepository? bookings = null, IPaymentRepository? payments = null)
    {
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindAsync(Arg.Any<ScheduleSlotId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(slot);

        var clients = Substitute.For<IClientRepository>();
        clients.FindAsync(Arg.Any<ClientId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(client);

        var paymentPolicies = Substitute.For<ITenantPaymentPolicyRepository>();
        if (timingPolicy is { } timing)
        {
            var policy = TenantPaymentPolicy.Create(_tenant, timing, DateTimeOffset.UtcNow);
            paymentPolicies.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>()).Returns(policy);
        }

        return new OrderOnBookingConfirmedHandler(
            orders, new OrderProvisioner(orders), Couponed(orders), slots, new PaymentPayerResolver(clients),
            trialPolicies ?? Substitute.For<ITenantTrialPolicyRepository>(),
            paymentPolicies,
            teacherPolicies ?? Substitute.For<IPractitionerPaymentPolicyRepository>(),
            clients,
            bookings ?? Substitute.For<IBookingRepository>(),
            payments ?? NoPayments(),
            NullLogger<OrderOnBookingConfirmedHandler>.Instance);
    }

    private DiscountCoupon? _coupon;

    private CouponOrderProvisioner Couponed(IOrderRepository orders)
    {
        var coupons = Substitute.For<IDiscountCouponRepository>();
        coupons.FindUsableAsync(_tenant, _clientId, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(_ => _coupon);
        return new CouponOrderProvisioner(orders, new OrderProvisioner(orders), coupons, TimeProvider.System);
    }

    // #8074 (DEC-455) — the coupon takes its percent off a class the studio sells, and nothing else.
    [Fact]
    public async Task ACoupon_TakesItsPercentOffTheClass_AndIsSpentOnItsOrder()
    {
        var orders = OrderRepository();
        _coupon = DiscountCoupon.Issue(_tenant, _clientId, 20, Guid.NewGuid(), TimeProvider.System.GetUtcNow());

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(20000, order.AmountDueKopecks);
        Assert.Equal(order.Id, _coupon.OrderId);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("membership", 0)]
    [InlineData("trial", 0)]
    [InlineData("practitioner", 25000)]
    public async Task ACoupon_IsNotTaken_ByAMembershipVisit_ATrial_OrAClassTheStudioDoesNotSell(string shape, long due)
    {
        var orders = OrderRepository();
        _coupon = DiscountCoupon.Issue(_tenant, _clientId, 20, Guid.NewGuid(), TimeProvider.System.GetUtcNow());
        var slot = shape == "practitioner" ? PricedSlot(25000, SlotOwner.Practitioner(PlatformActorId.New())) : PricedSlot(25000);

        await Handler(orders, slot).HandleAsync(
            Message(membershipId: shape == "membership" ? Guid.NewGuid() : null, isTrial: shape == "trial"), CancellationToken.None);

        Assert.Equal(due, Captured(orders).AmountDueKopecks);
        Assert.False(_coupon.IsRedeemed);
    }

    private static IPaymentRepository NoPayments(params Payment[] rows)
    {
        var payments = Substitute.For<IPaymentRepository>();
        payments.GetByOrderAsync(Arg.Any<OrderId>(), Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(rows.ToList());
        return payments;
    }

    // #12371 — the cancellation was handled first and found no order, so the creator must leave no debt on the cancelled booking.
    // The order still exists (#3656), voided.
    [Fact]
    public async Task ABookingAlreadyCancelled_GetsItsOrderVoided()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), bookings: Bookings(cancelled: true)).HandleAsync(Message(), CancellationToken.None);

        Assert.True(Captured(orders).IsVoided);
        await orders.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ABookingStillConfirmed_KeepsItsDebt()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), bookings: Bookings(cancelled: false)).HandleAsync(Message(), CancellationToken.None);

        Assert.False(Captured(orders).IsVoided);
    }

    // A replay over an order a reschedule has since moved to the successor booking: it pays for a class the student still comes to.
    [Fact]
    public async Task ARepointedOrderOfACancelledBooking_IsLeftStanding()
    {
        var existing = Order.Create(
            _tenant, ConnectionOwner.Studio(_tenant), PaymentClientId.ForCrmClient(_clientId),
            BookingPaymentOrderId.For(_bookingId), 25000, "Hatha", new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        existing.RepointSubject(BookingPaymentOrderId.For(Guid.NewGuid()), 25000, "Hatha", new DateTimeOffset(2030, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var orders = OrderRepository();
        orders.FindBySubjectRefAsync(_tenant, BookingPaymentOrderId.For(_bookingId), Arg.Any<CancellationToken>()).Returns(existing);

        await Handler(orders, PricedSlot(25000), bookings: Bookings(cancelled: true)).HandleAsync(Message(), CancellationToken.None);

        Assert.False(existing.IsVoided);
    }

    private IBookingRepository Bookings(bool cancelled)
    {
        var now = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var booking = Booking.Create(
            _tenant, new BookingClientId(_clientId), new BookingSlotId(_slotId),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: now.AddDays(2), nowUtc: now);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, now);
        if (cancelled)
            booking.CancelBecauseClassCancelled(now);
        var bookings = Substitute.For<IBookingRepository>();
        bookings.FindAsync(new BookingId(_bookingId), _tenant, Arg.Any<CancellationToken>()).Returns(booking);
        return bookings;
    }

    private static IOrderRepository OrderRepository()
    {
        var orders = Substitute.For<IOrderRepository>();
        orders.FindBySubjectRefAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns((Order?)null);
        return orders;
    }

    private ITenantTrialPolicyRepository TrialPolicyRepository(bool enabled, TrialPricingMode mode, long? discountedPriceKopecks)
    {
        var policy = TenantTrialPolicy.Create(_tenant, enabled, mode, discountedPriceKopecks, DateTimeOffset.UtcNow);
        var repository = Substitute.For<ITenantTrialPolicyRepository>();
        repository.FindByTenantAsync(_tenant, Arg.Any<CancellationToken>()).Returns(policy);
        return repository;
    }

    private static Order Captured(IOrderRepository orders) =>
        (Order)orders.ReceivedCalls()
            .First(c => c.GetMethodInfo().Name == nameof(IOrderRepository.AddAsync))
            .GetArguments()[0]!;

    // #4544 / DEC-094 rule 1 — the order records WHO is owed it, taken from the slot's owner and fixed
    // here with the amount. It is fixed at confirmation for the same reason the price is: re-deriving the
    // party later, from a slot that may since have been edited or deleted, is how a charge and its refund
    // come to resolve different accounts.
    [Fact]
    public async Task PracticionerOwnedClass_ProvisionsAnOrderPayableToThePractitioner()
    {
        var teacher = PlatformActorId.New();
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000, SlotOwner.Practitioner(teacher))).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(ConnectionOwner.Practitioner(teacher), order.Payee);
    }

    // The control — every slot that predates #4543 is studio-owned, and its order must still be the
    // venue's. Without this the test above would also pass on a handler that named the practitioner
    // unconditionally.
    [Fact]
    public async Task StudioOwnedClass_ProvisionsAnOrderPayableToTheStudio()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal(ConnectionOwner.Studio(_tenant), order.Payee);
    }

    private ScheduleSlot? PricedSlot(long? priceKopecks, SlotOwner? ownedBy = null)
    {
        var start = DateTimeOffset.UtcNow.AddDays(1);
        return ScheduleSlot.Create(
            _tenant, "Ранкова практика", new TimeRange(start, start.AddHours(1)), 10, "Hatha",
            HallId.New(), priceKopecks: priceKopecks, ownedBy: ownedBy);
    }

    private Client LinkedClient(Guid actorId)
    {
        var client = Client.Create(_tenant, "Marta", "Doroshenko", "m@example.com", gdprConsentGiven: true);
        client.Link(new PlatformActorId(actorId));
        return client;
    }

    // #5739 — this handler is the ONLY provisioner of an order that can genuinely have zero settlement
    // rows against it, so it is the one place that must carry the client's name onto the order itself:
    // GetOutstandingOrdersInWindowQuery has nowhere else to read one from until a checkout is attempted.
    [Fact]
    public async Task ProvisionsAnOrder_CarryingTheCrmClientsDisplayName()
    {
        var orders = OrderRepository();
        var client = Client.Create(_tenant, "Оксана", "Ткаченко", "o@example.com", gdprConsentGiven: true);

        await Handler(orders, PricedSlot(25000), client).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Equal("Оксана Ткаченко", order.ClientDisplayName);
    }

    // The control: a CRM client the drain cannot find (deleted between confirmation and drain) must not
    // crash the handler — it leaves the order with no name of its own, exactly as an order that predates
    // #5739 would read.
    [Fact]
    public async Task ProvisionsAnOrder_WithNoDisplayName_WhenTheCrmClientIsGone()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), client: null).HandleAsync(Message(), CancellationToken.None);

        var order = Captured(orders);
        Assert.Null(order.ClientDisplayName);
    }

    // #7323 — the «Оплатіть до» deadline rides OrderCreated. The control is the same booking under each other
    // policy: only Required, with something owed and a class still ahead, gets one.
    [Fact]
    public async Task RequiredPolicy_PricedClass_ReleaseOnExpiry_PayByIsThirtyMinutesBeforeTheStart()
    {
        var orders = OrderRepository();
        var slot = PricedSlot(25000)!;

        await Handler(orders, slot, timingPolicy: PaymentTimingPolicy.Required).HandleAsync(Message(), CancellationToken.None);

        var created = Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>());
        Assert.Equal(slot.ScheduledRange.StartUtc.AddMinutes(-30), created.PayByUtc);
        Assert.Equal(BookingPaymentOrderId.For(_bookingId), created.SubjectRef);
    }

    // #13513 — the class may be called off 3 h before its start, so the student is told to pay before that check.
    [Fact]
    public async Task RequiredPolicy_ClassWithAnAutoCancelRule_PayByIsTheCheckMoment()
    {
        var orders = OrderRepository();
        var slot = PricedSlot(25000)!;
        slot.SetMinBookingsRule(new MinBookingsRule(3, 3));

        await Handler(orders, slot, timingPolicy: PaymentTimingPolicy.Required).HandleAsync(Message(), CancellationToken.None);

        Assert.Equal(slot.ScheduledRange.StartUtc.AddHours(-3), Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc);
    }

    // #11745 — the deadline follows the teacher's own timing for her class, the hall's when she set none.
    [Theory]
    [InlineData(PaymentTimingPolicy.Required, PaymentTimingPolicy.Off, true)]
    [InlineData(PaymentTimingPolicy.Optional, PaymentTimingPolicy.Required, false)]
    [InlineData(null, PaymentTimingPolicy.Required, true)]
    [InlineData(null, PaymentTimingPolicy.Optional, false)]
    public async Task ATeachersClass_BookedByAStudioClient_StampsPayByFromHerTimingFirstAndTheHallsWhenNoneIsSet(
        PaymentTimingPolicy? teachers, PaymentTimingPolicy halls, bool hasPayBy)
    {
        var orders = OrderRepository();
        var teacher = PlatformActorId.New();
        var anchor = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var own = PractitionerPaymentPolicy.Create(teacher, anchor);
        own.Set(teachers, null, anchor);
        var teacherPolicies = Substitute.For<IPractitionerPaymentPolicyRepository>();
        teacherPolicies.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(own);

        await Handler(orders, PricedSlot(25000, SlotOwner.Practitioner(teacher)), timingPolicy: halls, teacherPolicies: teacherPolicies)
            .HandleAsync(Message(), CancellationToken.None);

        var created = Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>());
        Assert.Equal(hasPayBy, created.PayByUtc is not null);
    }

    [Theory]
    [InlineData(PaymentTimingPolicy.Required, true)]
    [InlineData(null, false)]
    public async Task ATeachersClass_BookedByTheStudentsOwnActor_HasADeadlineOnlyFromHerOwnWord(PaymentTimingPolicy? teachers, bool hasPayBy)
    {
        var orders = OrderRepository();
        var teacher = PlatformActorId.New();
        var anchor = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var own = PractitionerPaymentPolicy.Create(teacher, anchor);
        own.Set(teachers, null, anchor);
        var teacherPolicies = Substitute.For<IPractitionerPaymentPolicyRepository>();
        teacherPolicies.FindByActorAsync(teacher, Arg.Any<CancellationToken>()).Returns(own);
        var slot = PricedSlot(25000, SlotOwner.Practitioner(teacher));
        var handler = Handler(orders, slot, timingPolicy: PaymentTimingPolicy.Required, teacherPolicies: teacherPolicies);
        var message = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                _tenant, new BookingId(_bookingId),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfActor(PlatformActorId.New()),
                new BookingSlotId(_slotId), MembershipId: null, IsTrial: false, new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero))),
            new DateTimeOffset(2030, 1, 5, 9, 0, 0, TimeSpan.Zero));

        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(hasPayBy, Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc is not null);
    }

    // Owner C-1: without ReleaseOnExpiry the seat is held, so the deadline is the start of the class itself.
    [Theory]
    [InlineData(PaymentTimingPolicy.Off)]
    [InlineData(PaymentTimingPolicy.Optional)]
    public async Task OffOrOptionalPolicy_OrderCreatedHasNoPayBy(PaymentTimingPolicy policy)
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), timingPolicy: policy).HandleAsync(Message(), CancellationToken.None);

        Assert.Null(Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc);
    }

    [Fact]
    public async Task NoPolicyRow_ReadsAsOff_NoPayBy()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000)).HandleAsync(Message(), CancellationToken.None);

        Assert.Null(Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc);
    }

    [Fact]
    public async Task RequiredPolicy_FreeClass_OrderCreatedHasNoPayBy()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(null), timingPolicy: PaymentTimingPolicy.Required).HandleAsync(Message(), CancellationToken.None);

        Assert.Null(Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc);
    }

    [Fact]
    public async Task RequiredPolicy_MembershipVisit_OrderCreatedHasNoPayBy()
    {
        var orders = OrderRepository();

        await Handler(orders, PricedSlot(25000), timingPolicy: PaymentTimingPolicy.Required)
            .HandleAsync(Message(membershipId: Guid.NewGuid()), CancellationToken.None);

        Assert.Null(Assert.Single(Captured(orders).DomainEvents.OfType<PaymentsOrderCreated>()).PayByUtc);
    }

    // #8129 (owner 2026-10-20: «new price only for new bookings; existing and paid ones are not touched») — a booking has no price field; what it owes is fixed on its Payments
    // Order when BookingConfirmed drains, and EnsureAsync leaves an existing order as it stands. So a later edit of the CLASS price, through the real aggregate path, cannot reach
    // a booking made before it — including when that booking's confirmation is drained again (the outbox is at-least-once). A booking made after the edit pays the new price:
    // the control, without which "the old one kept its price" could just mean "nothing ever got a price".
    [Fact]
    public async Task AClassPriceEdit_DoesNotChangeThePriceOfABookingMadeBeforeIt()
    {
        var slot = PricedSlot(30000)!;
        slot.OpenBooking(silent: true);

        // booking A is confirmed while the class costs 300
        var ordersA = OrderRepository();
        await Handler(ordersA, slot).HandleAsync(Message(), CancellationToken.None);
        var orderA = Captured(ordersA);
        Assert.Equal(30000, orderA.AmountDueKopecks);

        // the host raises the price to 500 — the edit path, ended with ConcludeEdit
        slot.UpdateDetails(slot.Title, slot.Discipline ?? "Hatha", slot.HallId, slot.Capacity ?? 10, 50000, hallCapacity: null);
        slot.ConcludeEdit(DateTimeOffset.UtcNow);
        Assert.Equal(50000, slot.PriceKopecks);   // the edit DID land on the class

        // A's confirmation is drained again: the existing order is found and left exactly as it stands
        ordersA.FindBySubjectRefAsync(_tenant, BookingPaymentOrderId.For(_bookingId), Arg.Any<CancellationToken>()).Returns(orderA);
        await Handler(ordersA, slot).HandleAsync(Message(), CancellationToken.None);
        Assert.Equal(30000, orderA.AmountDueKopecks);
        await ordersA.Received(1).AddAsync(Arg.Any<Order>(), Arg.Any<CancellationToken>());   // the replay wrote NO second order at the new price

        // booking B is confirmed after the edit and owes the new price
        var ordersB = OrderRepository();
        var bookingB = Guid.NewGuid();
        var messageB = OutboxMessage.For(
            _tenant,
            "FlowOS.Modules.Booking.Domain.Events.BookingConfirmed",
            JsonSerializer.Serialize(new BookingConfirmed(
                _tenant,
                new BookingId(bookingB),
                FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubject.OfClient(new BookingClientId(_clientId)),
                new BookingSlotId(_slotId),
                MembershipId: null,
                IsTrial: false,
                DateTimeOffset.UtcNow)),
            DateTimeOffset.UtcNow);
        await Handler(ordersB, slot).HandleAsync(messageB, CancellationToken.None);
        Assert.Equal(50000, Captured(ordersB).AmountDueKopecks);
    }
}
