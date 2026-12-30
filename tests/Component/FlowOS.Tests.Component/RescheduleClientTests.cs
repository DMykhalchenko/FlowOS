using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// Reschedule is an orchestrated cancel-then-rebook (#2847), not a domain command. Its whole correctness
// is the ORDERING and the branch it takes when the new booking can't be made: the new booking is created
// FIRST, and the original is released ONLY on its success — so a full or failed new slot never costs the
// student the spot they already hold. These tests drive the real handlers over fake repositories through
// RescheduleClient's own IServiceScopeFactory, so the domain guards (Booking.Confirm's class_is_full,
// Booking.Cancel's window) run for real.
public sealed class RescheduleClientTests
{
    [Fact]
    public async Task Reschedule_NewSlotHasCapacity_BooksNewThenReleasesOriginal()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        // New booking created for the new slot...
        var added = Assert.Single(bookings.Added);
        Assert.Equal(new BookingSlotId(newSlot.Value), added.SlotId);
        // ...and only then the original released, stamped with the reschedule reason (a move, not an abandonment).
        Assert.Equal(BookingStatus.Cancelled, bookings.Seeded[originalBookingId].Status);
        Assert.Equal("reschedule", bookings.Seeded[originalBookingId].CancellationReasonCode);
    }

    [Fact]
    public async Task Reschedule_NewSlotFull_KeepsOriginal_AndMakesNoBooking()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, capacity: 1));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot)) { ConfirmedForNewSlot = 1 };
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NewSlotFull, outcome);
        Assert.Empty(bookings.Added);                                            // no new booking made
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[originalBookingId].Status); // original untouched
    }

    // #6223 — split from the old "any other reason" test: a duplicate active booking on the target is
    // its OWN outcome now (AlreadyBooked), not folded into the generic NewBookingFailed, because a
    // host-initiated transfer must surface it BY NAME rather than as an unexplained failure.
    [Fact]
    public async Task Reschedule_DuplicateActiveBookingOnNewSlot_ReportsAlreadyBooked_KeepsOriginalIntact()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        // A duplicate active booking on the new slot makes Confirm throw booking.duplicate_active_booking.
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot)) { HasActiveOnNewSlot = true };
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.AlreadyBooked, outcome);
        Assert.Empty(bookings.Added);
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[originalBookingId].Status);
    }

    [Fact]
    public async Task Reschedule_NewBookingFailsForOtherReason_KeepsOriginalIntact()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, bookingOpen: false));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NewBookingFailed, outcome);
        Assert.Empty(bookings.Added);
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[originalBookingId].Status);
    }

    [Fact]
    public async Task Reschedule_OriginalWasPaid_MovesTheOrder_AndWritesNoSecondSettlementRow()
    {
        // DEC-070 step 2 / ADR-0017 (#3443) — a paid original must never leave the new booking reading as
        // unpaid, AND must never produce a second settled row. Step 1 (#3414) got the first half right by
        // doing exactly what breaks the second: the money view showed one student payment twice.
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        // The new slot is priced the SAME as what was already paid (#3447) — the case this test covers is
        // "nothing about the price changed", isolated from the differently-priced cases below.
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, priceKopecks: 10_000));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Completed, amountKopecks: 10_000);
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var newBookingId = Assert.Single(bookings.Added).Id;

        // Nothing was minted. This is the assertion step 1 could not have made.
        Assert.Empty(payments.Added);

        // The one order moved: it still carries the original's reference (the trail back to the money is
        // the point of an append-only list) and now STANDS FOR the new booking.
        var order = Assert.Single(payments.Orders.Store);
        Assert.Equal(
            [BookingPaymentOrderId.For(originalBookingId.Value), BookingPaymentOrderId.For(newBookingId.Value)],
            order.SubjectRefs);
        Assert.Equal(BookingPaymentOrderId.For(newBookingId.Value), order.CurrentSubjectRef);

        // The effect the student actually sees: asking the new booking about money reads the same settled
        // ledger, so the pay key is withheld — because the order is settled, not because a row was copied
        // under a booking-derived key.
        var status = await new GetPaymentStatusByOrderIdQueryHandler(payments, payments.Orders).HandleAsync(
            new GetPaymentStatusByOrderIdQuery(tenantId, BookingPaymentOrderId.For(newBookingId.Value)),
            CancellationToken.None);
        Assert.Equal(PaymentStatus.Completed, status.Status);
        Assert.Equal(10_000, status.AmountKopecks);
    }

    // #3447 — the ruling case: a paid original moved onto a MORE expensive class restates what is owed
    // instead of leaving the order reading as fully settled at the old price.
    [Fact]
    public async Task Reschedule_OriginalWasPaid_MovesToAMoreExpensiveClass_RestatesTheBalanceUpward()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, priceKopecks: 15_000));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Completed, amountKopecks: 10_000);
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var newBookingId = Assert.Single(bookings.Added).Id;

        var order = Assert.Single(payments.Orders.Store);
        Assert.Equal(15_000, order.AmountDueKopecks);
        Assert.Empty(payments.Added); // no settlement row minted, only the balance restated

        var status = await new GetPaymentStatusByOrderIdQueryHandler(payments, payments.Orders).HandleAsync(
            new GetPaymentStatusByOrderIdQuery(tenantId, BookingPaymentOrderId.For(newBookingId.Value)),
            CancellationToken.None);
        // The Pay key reopens: the 5,000 difference is now outstanding.
        Assert.Equal(5_000, status.OutstandingKopecks);
    }

    // #11965 — a moved booking keeps where the person came from and the door they booked through: the host's «звідки» (#7635) read «QR» on the old
    // class and must read it on the new one, and a reschedule is not a booking «made by staff» that claims no door.
    [Fact]
    public async Task Reschedule_KeepsTheOriginalsAttributionAndDoor()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmedFromQr(tenantId, originalBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var moved = Assert.Single(bookings.Added);
        Assert.Equal("qr", moved.Attribution?.UtmSource);
        Assert.Equal("flowos", moved.Attribution?.UtmMedium);
        Assert.Equal(FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage, moved.BookedThrough);
        Assert.Equal(originalBookingId.Value, moved.RescheduledFromBookingId);
    }

    // #9044 — a discounted trial (list 350, owes 150) moved to a class at the same list price is still the trial and still owes 150: the move is the same
    // booking at another time, not a new sale at the class's list price.
    [Fact]
    public async Task Reschedule_OfADiscountedTrial_ToTheSameListPrice_StaysATrial_AndKeepsTheDiscountedAmount()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot, priceKopecks: 35_000), SeedSlot(tenantId, newSlot, priceKopecks: 35_000));
        var bookings = new FakeBookings(SeedConfirmedDiscountedTrial(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Pending, amountKopecks: 15_000);
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var moved = Assert.Single(bookings.Added);
        Assert.True(moved.IsTrial);
        Assert.True(moved.IsDiscountedTrial);
        Assert.Equal(15_000, Assert.Single(payments.Orders.Store).AmountDueKopecks);
    }

    // #9044 (review of #9062) — when the original's slot cannot be read, what the trial was sold against is unknown: the order keeps its amount, it does not take the whole new list price on top.
    [Fact]
    public async Task Reschedule_OfADiscountedTrial_WhoseOriginalSlotCannotBeRead_KeepsTheDiscountedAmount()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, newSlot, priceKopecks: 35_000));
        var bookings = new FakeBookings(SeedConfirmedDiscountedTrial(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Pending, amountKopecks: 15_000);
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        await client.RescheduleAsync(originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(15_000, Assert.Single(payments.Orders.Store).AmountDueKopecks);
    }

    // #12298 — a card charge goes back to the card: the move asks the provider itself, not the studio's «Куди повертаємо».
    [Fact]
    public async Task AHostMoveOfACardPaidBooking_AsksTheProviderForTheDifference()
    {
        var tenantId = TenantId.New();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, priceKopecks: 4_000));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Completed, amountKopecks: 10_000, provider: PaymentProvider.LiqPay);
        var provider = NSubstitute.Substitute.For<IRefundProvider>();
        provider.Provider.Returns(PaymentProvider.LiqPay);
        provider.RefundAsync(NSubstitute.Arg.Any<RefundReference>(), NSubstitute.Arg.Any<long>(), NSubstitute.Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new RefundResult(RefundOutcome.ConfirmedSuccess)));
        var client = BuildClient(slots, bookings, new FakeClients(), payments, refundProvider: provider);

        await client.TransferAsync(originalSlot.Value, originalBookingId.Value, newSlot.Value, Guid.NewGuid(), CancellationToken.None);

        await provider.Received(1).RefundAsync(NSubstitute.Arg.Any<RefundReference>(), 6_000, NSubstitute.Arg.Any<CancellationToken>());
    }

    // #12298 / D52-X69 item 4 — a paid booking moved by its own person onto a CHEAPER class: the difference goes back the way it was paid, also after
    // the free-cancellation deadline (owner, 2026-12-07).
    [Theory]
    [InlineData(48)]
    [InlineData(1)]
    public async Task Reschedule_OriginalWasPaid_MovesToACheaperClass_ReturnsTheDifferenceHoweverLate(int hoursToClass)
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(
            SeedSlot(tenantId, originalSlot, startOffset: TimeSpan.FromHours(hoursToClass)), SeedSlot(tenantId, newSlot, priceKopecks: 4_000));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(originalBookingId.Value), PaymentStatus.Completed, amountKopecks: 10_000);
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);

        var order = Assert.Single(payments.Orders.Store);
        Assert.Equal(4_000, order.AmountDueKopecks);

        var charge = payments.Seeded(tenantId, BookingPaymentOrderId.For(originalBookingId.Value));
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(6_000, charge.RefundOwedKopecks);
        Assert.DoesNotContain(payments.Added, p => p.Kind is SettlementKind.CreditOwed);

        // The order still reads as settled — what is owed back does not turn a paid order into an outstanding one.
        var settlements = await payments.GetByOrderAsync(order.Id, tenantId, CancellationToken.None);
        Assert.True(order.IsSettled(settlements.Select(SettlementLine.From)));
    }

    [Fact]
    public async Task Reschedule_OriginalWasNeverPaid_CreatesNoOrderAndNoSettlementRow()
    {
        // A booking that never reached checkout has no order at all, so there is nothing to repoint. The
        // reschedule must not INVENT one — an order states what is owed, and creating it here would put a
        // debt on a student the studio never charged.
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var payments = new FakePayments(); // no payment row for the original at all
        var client = BuildClient(slots, bookings, new FakeClients(), payments);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        Assert.Empty(payments.Added);
        Assert.Empty(payments.Orders.Store);
    }

    [Fact]
    public async Task Reschedule_OriginalAlreadyStarted_BooksNewButReportsOriginalNotReleased()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        // Original slot is in the PAST: even with the reschedule window waiver (window = 0), Booking.Cancel
        // refuses a class that has already started (now > start). The new booking still lands; the student
        // is told the original could not be released rather than silently left holding both.
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot, startOffset: TimeSpan.FromHours(-2)), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.OriginalNotReleased, outcome);
        Assert.Single(bookings.Added);                                          // new booking WAS created (new-first)
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[originalBookingId].Status);
    }

    // #6223 — the feature's own core claim, as a test: a HOST transfers a PARTICIPANT's booking, and the
    // new booking must be made against THAT participant's own CRM ClientId — never derived from any
    // actor at all (TransferAsync takes no PlatformActorId; there is none to derive from by construction).
    [Fact]
    public async Task Transfer_MovesTheParticipantsOwnClientId_ReasonCodeDistinguishesItFromSelfService()
    {
        var tenantId = TenantId.New();
        var participantClientId = Guid.NewGuid();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.TransferAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, participantClientId, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var added = Assert.Single(bookings.Added);
        Assert.Equal(new BookingClientId(participantClientId), added.ClientId);
        // The original is released under the HOST'S OWN reason code, distinct from self-service "reschedule"
        // (#6223's own "Events Affected" recommendation) — so the ledger can tell the two apart.
        Assert.Equal("host_transfer", bookings.Seeded[originalBookingId].CancellationReasonCode);
    }

    // Same phone-only/unlinked-participant guarantee the issue calls out explicitly: TransferAsync needs
    // no PlatformActorId to resolve a destination, so an unlinked client (no platform account at all)
    // moves exactly like a linked one — nothing here ever falls back to deriving a client from an actor.
    [Fact]
    public async Task Transfer_WorksForAPhoneOnlyUnlinkedParticipant_NoActorRequired()
    {
        var tenantId = TenantId.New();
        var unlinkedClientId = Guid.NewGuid();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        // No PlatformActorId anywhere in this test — TransferAsync's signature has none to give.
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.TransferAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, unlinkedClientId, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        Assert.Equal(new BookingClientId(unlinkedClientId), Assert.Single(bookings.Added).ClientId);
    }

    [Fact]
    public async Task Transfer_TargetAlreadyBooked_RefusesByName_KeepsOriginalIntact()
    {
        var tenantId = TenantId.New();
        var participantClientId = Guid.NewGuid();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot)) { HasActiveOnNewSlot = true };
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.TransferAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, participantClientId, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.AlreadyBooked, outcome);
        Assert.Empty(bookings.Added);
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[originalBookingId].Status);
    }

    // #6223's owner-ruled per-participant BEST-EFFORT: whoever fits moves; a participant whose target has
    // since filled keeps their original booking, surfaced individually — never an all-or-nothing rollback.
    [Fact]
    public async Task TransferParticipants_OneTargetFull_MovesTheOthers_AndKeepsThatOnesOriginalBookingIntact()
    {
        var tenantId = TenantId.New();
        var fitsClientId = Guid.NewGuid();
        var doesNotFitClientId = Guid.NewGuid();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var fitsBookingId = BookingId.New();
        var doesNotFitBookingId = BookingId.New();

        // Capacity 1: the FIRST CreateBooking call fills it, so whichever participant is processed second
        // meets a slot that "has since filled" mid-batch (the exact race the ruling names).
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot, capacity: 1));
        var bookings = new FakeBookings(
            SeedConfirmed(tenantId, fitsBookingId, originalSlot),
            SeedConfirmed(tenantId, doesNotFitBookingId, originalSlot));
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcomes = await client.TransferParticipantsAsync(
            originalSlot.Value, newSlot.Value,
            [(fitsBookingId.Value, fitsClientId), (doesNotFitBookingId.Value, doesNotFitClientId)],
            CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcomes[fitsBookingId.Value]);
        Assert.Equal(RescheduleOutcome.NewSlotFull, outcomes[doesNotFitBookingId.Value]);
        // The one who fit: original released, new booking made for THEIR OWN ClientId.
        Assert.Equal(BookingStatus.Cancelled, bookings.Seeded[fitsBookingId].Status);
        Assert.Single(bookings.Added);
        Assert.Equal(new BookingClientId(fitsClientId), bookings.Added[0].ClientId);
        // The one who didn't: original untouched, no new booking made for them at all — never a batch
        // rollback of the one who already moved.
        Assert.Equal(BookingStatus.Confirmed, bookings.Seeded[doesNotFitBookingId].Status);
    }

    [Theory]
    [InlineData(true, RescheduleOutcome.NotFound, 0)]
    [InlineData(false, RescheduleOutcome.Rescheduled, 1)]
    public async Task Reschedule_OntoAPractitionersClassInTheHall_FollowsTheRouteByOwnerFlag(
        bool routeByOwner, RescheduleOutcome expected, int bookingsAdded)
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();

        var slots = new FakeSlots(
            SeedSlot(tenantId, originalSlot),
            SeedSlot(tenantId, newSlot, owner: SlotOwner.Practitioner(PlatformActorId.New())));
        var bookings = new FakeBookings(SeedConfirmed(tenantId, originalBookingId, originalSlot));
        var clients = new FakeClients();
        var client = BuildClient(slots, bookings, clients, routeByOwner: routeByOwner);

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(expected, outcome);
        Assert.Equal(bookingsAdded, bookings.Added.Count);
        Assert.Equal(
            routeByOwner ? BookingStatus.Confirmed : BookingStatus.Cancelled, bookings.Seeded[originalBookingId].Status);
    }

    // #11737 — a booking made as the actor (a class in a rented hall) is not moved onto a studio's class: no client is minted and the booking stays.
    [Fact]
    public async Task Reschedule_ABookingMadeAsTheActor_IsRefused_MintsNoClientAndKeepsIt()
    {
        var tenantId = TenantId.New();
        var actor = new PlatformActorId(Guid.NewGuid());
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var now = new DateTimeOffset(2099, 1, 5, 9, 0, 0, TimeSpan.Zero);
        var original = Booking.CreateForActorOnTenantSlot(
            actor, tenantId, new BookingSlotId(originalSlot.Value), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddDays(2), nowUtc: now);
        original.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, now);
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot), SeedSlot(tenantId, newSlot));
        var bookings = new FakeBookings(original);
        var clients = new FakeClients();
        var client = BuildClient(slots, bookings, clients);

        var outcome = await client.RescheduleAsync(originalSlot.Value, original.Id.Value, newSlot.Value, actor, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NotFound, outcome);
        Assert.Empty(bookings.Added);
        Assert.Empty(clients.Added);
        Assert.Equal(BookingStatus.Confirmed, original.Status);
    }

    // D52-X69 (#12188) — the person's «Погодитись» to a space's proposal to move them. The held seat is confirmed first; only then the original is released,
    // so a full or lapsed proposal never costs the person the class they hold.
    private static (Booking Proposal, ScheduleSlot OriginalSlot, ScheduleSlot NewSlot) ProposalOf(
        TenantId tenantId, PlatformActorId answer, Booking original, ScheduleSlotId originalSlotId, ScheduleSlotId newSlotId, int newCapacity = 10, long? newPrice = null)
    {
        var originalSlot = SeedSlot(tenantId, originalSlotId);
        var newSlot = SeedSlot(tenantId, newSlotId, capacity: newCapacity, priceKopecks: newPrice);
        var originalStart = originalSlot.ScheduledRange.StartUtc;
        var proposal = Booking.ProposeTransfer(
            PlatformActorId.New(), answer, original.Subject, original.Id, originalStart, tenantId, new BookingSlotId(newSlotId.Value),
            studentIsSlotInstructor: false, slotStatusIsBookingOpen: true, newSlot.ScheduledRange.StartUtc, originalStart.AddDays(-2));
        return (proposal, originalSlot, newSlot);
    }

    // D52-X69 (#12188; board EventMoveStudent) — the host's «Запропонувати»: the seat is held on the new class, nothing else moves.
    [Fact]
    public async Task ProposeTransfer_HoldsTheSeatOnTheNewClass_AndLeavesTheOriginalConfirmed()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var host = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var bookings = new FakeBookings(original);
        var client = BuildClient(new FakeSlots(SeedSlot(tenantId, originalSlotId), SeedSlot(tenantId, newSlotId)), bookings, new FakeClients());

        var outcome = await client.ProposeTransferAsync(host, answer, original.Id.Value, newSlotId.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var proposal = Assert.Single(bookings.Added);
        Assert.True(proposal.IsOpenTransferProposal);
        Assert.Equal(answer.Value, proposal.TransferAnswerActorId);
        Assert.Equal(host.Value, proposal.InvitedByActorId);
        Assert.Equal(original.Id.Value, proposal.TransferFromBookingId);
        Assert.Equal(new BookingSlotId(newSlotId.Value), proposal.SlotId);
        Assert.Equal(BookingStatus.Confirmed, original.Status);
    }

    [Fact]
    public async Task ProposeTransfer_ToAFullClass_HoldsNothing()
    {
        var tenantId = TenantId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var bookings = new FakeBookings(original) { ConfirmedForNewSlot = 1 };
        var client = BuildClient(new FakeSlots(SeedSlot(tenantId, originalSlotId), SeedSlot(tenantId, newSlotId, capacity: 1)), bookings, new FakeClients());

        var outcome = await client.ProposeTransferAsync(PlatformActorId.New(), PlatformActorId.New(), original.Id.Value, newSlotId.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NewSlotFull, outcome);
        Assert.Empty(bookings.Added);
    }

    [Fact]
    public async Task ProposeTransfer_WithLessThanTwoHoursToTheOriginalClass_SaysItIsTooLate()
    {
        var tenantId = TenantId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var bookings = new FakeBookings(original);
        var client = BuildClient(new FakeSlots(SeedSlot(tenantId, originalSlotId, startOffset: TimeSpan.FromMinutes(90)), SeedSlot(tenantId, newSlotId)), bookings, new FakeClients());

        var outcome = await client.ProposeTransferAsync(PlatformActorId.New(), PlatformActorId.New(), original.Id.Value, newSlotId.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.ProposalExpired, outcome);
        Assert.Empty(bookings.Added);
    }

    [Fact]
    public async Task ProposeTransfer_TwiceForTheSameBooking_SaysItWasAlreadyProposed_AndHoldsOneSeat()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var other = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var bookings = new FakeBookings(original);
        var client = BuildClient(new FakeSlots(SeedSlot(tenantId, originalSlotId), SeedSlot(tenantId, newSlotId), SeedSlot(tenantId, other)), bookings, new FakeClients());

        Assert.Equal(RescheduleOutcome.Rescheduled, await client.ProposeTransferAsync(PlatformActorId.New(), answer, original.Id.Value, newSlotId.Value, CancellationToken.None));
        Assert.Equal(RescheduleOutcome.AlreadyBooked, await client.ProposeTransferAsync(PlatformActorId.New(), answer, original.Id.Value, other.Value, CancellationToken.None));

        Assert.Single(bookings.Added);
    }

    [Fact]
    public async Task AcceptTransferProposal_ConfirmsTheHeldSeat_ThenReleasesTheOriginalWithTheHostTransferReason()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (proposal, originalSlot, newSlot) = ProposalOf(tenantId, answer, original, originalSlotId, newSlotId);
        var bookings = new FakeBookings(original);
        bookings.Proposals[proposal.Id] = proposal;
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients());

        var outcome = await client.AcceptTransferProposalAsync(answer, proposal.Id.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        Assert.Equal(BookingStatus.Confirmed, proposal.Status);
        Assert.Equal(BookingStatus.Cancelled, original.Status);
        Assert.Equal("host_transfer", original.CancellationReasonCode);
    }

    [Fact]
    public async Task AcceptTransferProposal_ByAnotherAccount_ChangesNothing()
    {
        var tenantId = TenantId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (proposal, originalSlot, newSlot) = ProposalOf(tenantId, PlatformActorId.New(), original, originalSlotId, newSlotId);
        var bookings = new FakeBookings(original);
        bookings.Proposals[proposal.Id] = proposal;
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients());

        var outcome = await client.AcceptTransferProposalAsync(PlatformActorId.New(), proposal.Id.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NotFound, outcome);
        Assert.Equal(BookingStatus.Requested, proposal.Status);
        Assert.Equal(BookingStatus.Confirmed, original.Status);
    }

    [Fact]
    public async Task AcceptTransferProposal_WhenTheNewClassFilledMeanwhile_KeepsTheOriginal()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var newSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (proposal, originalSlot, newSlot) = ProposalOf(tenantId, answer, original, originalSlotId, newSlotId, newCapacity: 1);
        var bookings = new FakeBookings(original) { ConfirmedForNewSlot = 1 };
        bookings.Proposals[proposal.Id] = proposal;
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients());

        var outcome = await client.AcceptTransferProposalAsync(answer, proposal.Id.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.NewSlotFull, outcome);
        Assert.Equal(BookingStatus.Confirmed, original.Status);
        Assert.Equal(BookingStatus.Requested, proposal.Status);
    }

    [Fact]
    public async Task DeclineAndWithdraw_EndTheProposal_ByTheirOwnPerson_AndLeaveTheOriginalAsItWas()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (declined, originalSlot, newSlot) = ProposalOf(tenantId, answer, original, originalSlotId, ScheduleSlotId.New());
        var (withdrawn, _, _) = ProposalOf(tenantId, answer, original, originalSlotId, ScheduleSlotId.New());
        var host = new PlatformActorId(withdrawn.InvitedByActorId!.Value);
        var bookings = new FakeBookings(original);
        bookings.Proposals[declined.Id] = declined;
        bookings.Proposals[withdrawn.Id] = withdrawn;
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients());

        Assert.Equal(RescheduleOutcome.NotFound, await client.DeclineTransferProposalAsync(PlatformActorId.New(), declined.Id.Value, CancellationToken.None));
        Assert.Equal(RescheduleOutcome.Rescheduled, await client.DeclineTransferProposalAsync(answer, declined.Id.Value, CancellationToken.None));
        Assert.Equal("transfer_declined", declined.CancellationReasonCode);

        Assert.Equal(RescheduleOutcome.NotFound, await client.WithdrawTransferProposalAsync(answer, withdrawn.Id.Value, CancellationToken.None));
        Assert.Equal(RescheduleOutcome.Rescheduled, await client.WithdrawTransferProposalAsync(host, withdrawn.Id.Value, CancellationToken.None));
        Assert.Equal("transfer_withdrawn", withdrawn.CancellationReasonCode);

        Assert.Equal(BookingStatus.Confirmed, original.Status);
    }

    // D52-X69a — the person agreed to a cheaper class: the charge is owed back for the difference and no credit is minted. (A charge taken by hand is never started
    // as a card refund; it stays owed to whoever received the money.)
    [Fact]
    public async Task AcceptTransferProposal_ToACheaperClass_MarksTheChargeOwedForTheDifference_AndMintsNoCredit()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (proposal, originalSlot, newSlot) = ProposalOf(tenantId, answer, original, originalSlotId, ScheduleSlotId.New(), newPrice: 10_000);
        var bookings = new FakeBookings(original);
        bookings.Proposals[proposal.Id] = proposal;
        var payments = new FakePayments();
        payments.Seed(tenantId, BookingPaymentOrderId.For(original.Id.Value), PaymentStatus.Accepted, 40_000);
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients(), payments);

        var outcome = await client.AcceptTransferProposalAsync(answer, proposal.Id.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        var order = payments.Orders.Store.Single();
        var rows = await payments.GetByOrderAsync(order.Id, tenantId, CancellationToken.None);
        var charge = Assert.Single(rows, p => p.Kind is SettlementKind.Charge);
        Assert.Equal(PaymentStatus.RefundOwed, charge.Status);
        Assert.Equal(30_000, charge.RefundOwedKopecks);
        Assert.DoesNotContain(rows, p => p.Kind is SettlementKind.CreditOwed);
    }

    [Fact]
    public async Task Decline_OfAnAlreadyAnsweredProposal_IsNamedNotThrown()
    {
        var tenantId = TenantId.New();
        var answer = PlatformActorId.New();
        var originalSlotId = ScheduleSlotId.New();
        var original = SeedConfirmed(tenantId, BookingId.New(), originalSlotId);
        var (proposal, originalSlot, newSlot) = ProposalOf(tenantId, answer, original, originalSlotId, ScheduleSlotId.New());
        var bookings = new FakeBookings(original);
        bookings.Proposals[proposal.Id] = proposal;
        var client = BuildClient(new FakeSlots(originalSlot, newSlot), bookings, new FakeClients());
        await client.DeclineTransferProposalAsync(answer, proposal.Id.Value, CancellationToken.None);

        Assert.Equal(RescheduleOutcome.ProposalExpired, await client.DeclineTransferProposalAsync(answer, proposal.Id.Value, CancellationToken.None));
    }

    private static RescheduleClient BuildClient(FakeSlots slots, FakeBookings bookings, FakeClients clients, FakePayments? payments = null, bool routeByOwner = false, int studioWindowHours = 4, IRefundProvider? refundProvider = null)
    {
        payments ??= new FakePayments();

        var services = new ServiceCollection();
        services.AddSingleton<IScheduleSlotRepository>(slots);
        services.AddSingleton<IStudioInstructorRepository>(new ThrowingInstructors());
        services.AddSingleton<IHallRepository>(new NullHalls());
        services.AddSingleton<IBookingRepository>(bookings);
        services.AddSingleton<IClientRepository>(clients);
        services.AddSingleton<IPaymentRepository>(payments);
        services.AddSingleton<IOrderRepository>(payments.Orders);
        // Explicit factories so the optional IMembershipValidationPort ctor arg stays null without DI trying
        // to resolve it, and each handler is scope-resolvable exactly as production registers it.
        services.AddScoped(sp => new GetEventDetailHandler(
            sp.GetRequiredService<IScheduleSlotRepository>(), sp.GetRequiredService<IStudioInstructorRepository>(), sp.GetRequiredService<IHallRepository>()));
        services.AddScoped(sp => new ResolveOrCreateLinkedClientHandler(sp.GetRequiredService<IClientRepository>()));
        services.AddScoped<FlowOS.Web.Booking.ILinkedClientCommandLookup>(_ => new FixedLinkedClientCommandLookup());
        services.AddScoped(sp => new CreateBookingHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new CancelBookingHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new AcceptBookingTransferHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new DeclineBookingTransferHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new WithdrawBookingTransferHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new ProposeBookingTransferHandler(sp.GetRequiredService<IBookingRepository>()));
        services.AddScoped(sp => new GetPaymentStatusByOrderIdQueryHandler(sp.GetRequiredService<IPaymentRepository>(), sp.GetRequiredService<IOrderRepository>()));
        var flags = NSubstitute.Substitute.For<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>();
        flags.IsEnabled(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.BookingRouteByOwner).Returns(routeByOwner);
        services.AddScoped(_ => new ActorSlotBooker(null!, null!, flags));
        services.AddSingleton(TimeProvider.System);
        // D52-X70 (#12332) — whether an own move is past the deadline of the class being left: the studio's window (a studio class), so no teacher profile is needed.
        var tenantStatus = NSubstitute.Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantStatusQuery>();
        tenantStatus.GetCancellationWindowHoursAsync(NSubstitute.Arg.Any<TenantId>(), NSubstitute.Arg.Any<CancellationToken>()).Returns(studioWindowHours);
        services.AddSingleton(tenantStatus);
        services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Modules.Practitioner.Application.Queries.IPractitionerProfileRepository>());
        if (refundProvider is not null)
        {
            services.AddScoped(sp => new SettleRefundHandler(
                sp.GetRequiredService<IPaymentRepository>(), sp.GetRequiredService<IOrderRepository>(), new RefundProviderRegistry([refundProvider])));
        }

        services.AddScoped(sp => new RepointOrderSubjectHandler(sp.GetRequiredService<IOrderRepository>(), sp.GetRequiredService<IPaymentRepository>(), Substitute.For<IDiscountCouponRepository>()));

        // #3096 — the reschedulers here hold no memberships, so the lookup answers null: pay-per-class.
        var memberships = NSubstitute.Substitute.For<FlowOS.Modules.Memberships.Application.Queries.IMembershipRepository>();
        memberships
            .GetByClientAsync(
                NSubstitute.Arg.Any<TenantId>(),
                NSubstitute.Arg.Any<FlowOS.Modules.Memberships.Domain.ValueObjects.MembershipClientId>(),
                NSubstitute.Arg.Any<int>(),
                NSubstitute.Arg.Any<int>(),
                NSubstitute.Arg.Any<CancellationToken>())
            .Returns(Array.Empty<FlowOS.Modules.Memberships.Domain.Aggregates.Membership>());
        services.AddScoped(_ => new UsableMembershipLookup(
            new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipQueryHandler(
                new FlowOS.Modules.Memberships.Application.Queries.GetUsableMembershipsQueryHandler(memberships)),
            new FlowOS.Web.Scheduling.StudioTime(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build()),
            FixedSlotFormat.Group));

        var provider = services.BuildServiceProvider();
        return new RescheduleClient(provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<RescheduleClient>.Instance);
    }

    private static ScheduleSlot SeedSlot(
        TenantId tenantId, ScheduleSlotId slotId, int capacity = 10, TimeSpan? startOffset = null,
        long? priceKopecks = null, bool bookingOpen = true, SlotOwner? owner = null)
    {
        var start = DateTimeOffset.UtcNow + (startOffset ?? TimeSpan.FromDays(1));
        // CreateHistoricalFixture, not Create: some callers pass a negative startOffset to seed an
        // already-started slot (Reschedule_OriginalAlreadyStarted_...), which Create refuses since #3351.
        var slot = ScheduleSlot.CreateHistoricalFixture(
            tenantId, "Vinyasa Flow", new TimeRange(start, start.AddHours(1)), capacity, "Vinyasa", HallId.New(),
            priceKopecks: priceKopecks, ownedBy: owner);
        // #4343 — CreateHistoricalFixture, like Create, starts a slot at Draft; RescheduleClient now reads
        // the real status, so every fixture here (including the already-started ones, refused on TIME, not
        // status) must be BookingOpen to keep testing what each test's own name says it tests — unless the
        // test wants exactly the Draft refusal (#6223's "other failure" case, `booking.slot_not_open_for_booking`).
        if (bookingOpen)
            slot.OpenBooking();
        typeof(ScheduleSlot).GetProperty(nameof(ScheduleSlot.Id))!.SetValue(slot, slotId);
        return slot;
    }

    // D52-X70 (#12332) — 4 h window: a class 48 h ahead is left in time, one 1 h ahead is not.
    [Theory]
    [InlineData(48, false, false)]
    [InlineData(1, false, true)]
    [InlineData(48, true, true)]
    public async Task OwnMove_MarksTheNewBooking_WhenTheDeadlineIsPast_OrWasMissedEarlierInTheChain(int hoursToClass, bool alreadyMarked, bool expected)
    {
        var tenantId = TenantId.New();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot, startOffset: TimeSpan.FromHours(hoursToClass)), SeedSlot(tenantId, newSlot));
        var original = SeedConfirmed(tenantId, originalBookingId, originalSlot);
        typeof(Booking).GetProperty(nameof(Booking.MovedAfterCancellationDeadline))!.SetValue(original, alreadyMarked);
        var bookings = new FakeBookings(original);
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.RescheduleAsync(
            originalSlot.Value, originalBookingId.Value, newSlot.Value, new PlatformActorId(Guid.NewGuid()), CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        Assert.Equal(expected, Assert.Single(bookings.Added).MovedAfterCancellationDeadline);
    }

    [Fact]
    public async Task HostMove_PastTheDeadline_LeavesTheNewBookingItsOwnDeadline()
    {
        var tenantId = TenantId.New();
        var originalSlot = ScheduleSlotId.New();
        var newSlot = ScheduleSlotId.New();
        var originalBookingId = BookingId.New();
        var slots = new FakeSlots(SeedSlot(tenantId, originalSlot, startOffset: TimeSpan.FromHours(1)), SeedSlot(tenantId, newSlot));
        var original = SeedConfirmed(tenantId, originalBookingId, originalSlot);
        typeof(Booking).GetProperty(nameof(Booking.MovedAfterCancellationDeadline))!.SetValue(original, true);
        var bookings = new FakeBookings(original);
        var client = BuildClient(slots, bookings, new FakeClients());

        var outcome = await client.TransferAsync(originalSlot.Value, originalBookingId.Value, newSlot.Value, Guid.NewGuid(), CancellationToken.None);

        Assert.Equal(RescheduleOutcome.Rescheduled, outcome);
        Assert.False(Assert.Single(bookings.Added).MovedAfterCancellationDeadline);
    }

    private static Booking SeedConfirmedDiscountedTrial(TenantId tenantId, BookingId bookingId, ScheduleSlotId slotId)
    {
        var booking = Booking.Create(tenantId, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2026, 1, 13, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2026, 1, 12, 8, 0, 0, TimeSpan.Zero), trialRequested: true, trialIsDiscounted: true, slotIsRegularClass: true);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        typeof(Booking).GetProperty(nameof(Booking.Id))!.SetValue(booking, bookingId);
        booking.ClearDomainEvents();
        return booking;
    }

    private static Booking SeedConfirmedFromQr(TenantId tenantId, BookingId bookingId, ScheduleSlotId slotId)
    {
        var booking = Booking.Create(tenantId, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: new DateTimeOffset(2026, 1, 13, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2026, 1, 12, 8, 0, 0, TimeSpan.Zero),
            attribution: FlowOS.BuildingBlocks.Domain.Attribution.AttributionInfo.Capture("qr", "flowos", null, null, null, null),
            bookedThrough: FlowOS.Modules.Booking.Domain.ValueObjects.BookedThrough.PublicPage);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        typeof(Booking).GetProperty(nameof(Booking.Id))!.SetValue(booking, bookingId);
        booking.ClearDomainEvents();
        return booking;
    }

    private static Booking SeedConfirmed(TenantId tenantId, BookingId bookingId, ScheduleSlotId slotId)
    {
        var booking = Booking.Create(tenantId, new BookingClientId(Guid.NewGuid()), new BookingSlotId(slotId.Value), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        typeof(Booking).GetProperty(nameof(Booking.Id))!.SetValue(booking, bookingId);
        booking.ClearDomainEvents();
        return booking;
    }

    private sealed class FakeSlots(params ScheduleSlot[] seeded) : IScheduleSlotRepository
    {
        private readonly Dictionary<ScheduleSlotId, ScheduleSlot> _byId = seeded.ToDictionary(s => s.Id);

        public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken ct)
            => Task.FromResult(_byId.GetValueOrDefault(id));

        public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken ct) => throw new NotSupportedException();

        public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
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

    private sealed class FakeBookings(params Booking[] seeded) : IBookingRepository
    {
        public Dictionary<BookingId, Booking> Seeded { get; } = seeded.ToDictionary(b => b.Id);
        public List<Booking> Added { get; } = [];
        public int ConfirmedForNewSlot { get; set; }
        public bool HasActiveOnNewSlot { get; set; }

        public Task<Booking?> FindAsync(BookingId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(Seeded.GetValueOrDefault(id));

        // The seeded original is on its own slot; a positive count / active flag models the NEW slot only.
        // #6223 — ConfirmedForNewSlot is the STARTING count; Added is folded in too, so a SECOND call
        // within the same test (TransferParticipantsAsync's own per-participant loop) sees whatever the
        // first call actually booked — the same thing a real repository would answer, and the only way to
        // model "the target filled mid-batch" without a second, disconnected fake mechanism.
        public Task<IReadOnlyDictionary<BookingSlotId, int>> CountConfirmedForSlotsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(slotIds.Where(id => ConfirmedForNewSlot > 0 && !Seeded.Values.Any(b => b.SlotId == id)).ToDictionary(id => id, _ => ConfirmedForNewSlot));
        public Task<int> CountConfirmedForSlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct)
            => Task.FromResult(Seeded.Values.Any(b => b.SlotId == slotId && b.Status == BookingStatus.Confirmed)
                ? 0
                : ConfirmedForNewSlot + Added.Count(b => b.SlotId == slotId && b.Status == BookingStatus.Confirmed));

        public Task<bool> HasActiveBookingForSlotAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct)
            => Task.FromResult(HasActiveOnNewSlot);

        // #5159 — the venue-less counterpart. Reschedule is a Client-subject flow; this axis is not
        // exercised here, so it throws rather than answering `false`.
        public Task<bool> HasActiveBookingForSlotByActorAsync(PlatformActorId actorId, BookingSlotId slotId, CancellationToken ct)
            => throw new NotSupportedException();

        // #7486 — the merge of two clients moves every booking of the retired one; unexercised in this suite.
        public Task<IReadOnlyList<Booking>> FindAllByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasActiveBookingForSlotByClientAsync(TenantId tenantId, BookingClientId clientId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        // #6092, DEC-137 §4 — the account-merge re-point step, unexercised in this suite.
        public Task<IReadOnlyList<Booking>> FindByActorSubjectAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>(Seeded.Values
                .Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor && b.SubjectId == actorId.Value).ToList());

        public Task AddAsync(Booking booking, CancellationToken ct)
        {
            Added.Add(booking);
            return Task.CompletedTask;
        }

        // D52-X69 (#12188) — a space's proposal to move a person, and the read of the booking it would replace.
        public Dictionary<BookingId, Booking> Proposals { get; } = [];
        public Task<IReadOnlyList<Booking>> GetByIdsAsync(IReadOnlyCollection<BookingId> ids, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Booking>>(Seeded.Values.Concat(Proposals.Values).Where(b => ids.Contains(b.Id)).ToList());
        public Task<Booking?> FindTransferProposalAsync(BookingId id, CancellationToken ct) => Task.FromResult(Proposals.GetValueOrDefault(id));
        public Task<Booking?> FindOpenTransferProposalForBookingAsync(BookingId fromBookingId, DateTimeOffset nowUtc, CancellationToken ct)
            => Task.FromResult<Booking?>(Proposals.Values.Concat(Added.Where(b => b.IsTransferProposal)).FirstOrDefault(b => b.TransferFromBookingId == fromBookingId.Value && b.IsOpenTransferProposal));
        public Task<IReadOnlyDictionary<BookingSlotId, int>> CountHeldInvitationsForSlotsAsync(IReadOnlyCollection<BookingSlotId> slotIds, DateTimeOffset nowUtc, CancellationToken ct)
            => Task.FromResult<IReadOnlyDictionary<BookingSlotId, int>>(Proposals.Values
                .Where(b => b.IsOpenTransferProposal && b.InviteExpiresAtUtc > nowUtc && slotIds.Contains(b.SlotId))
                .GroupBy(b => b.SlotId).ToDictionary(g => g.Key, g => g.Count()));

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
        public Task<TResult> ExecuteUnderSlotCapacityLockAsync<TResult>(SlotId slotId, Func<CancellationToken, Task<TResult>> work, CancellationToken ct) => work(ct);

        public Task<IReadOnlyList<Booking>> GetBySlotIdsAsync(IReadOnlyCollection<BookingSlotId> slotIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAsync(TenantId tenantId, BookingClientId clientId, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsForSlotsAsync(IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.SlotId> slotIds, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>>([]);

        public Task<IReadOnlyList<FlowOS.Modules.Booking.Application.Queries.BookingAttributionRow>> GetAttributionRowsAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenant, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetByClientAcrossTenantsAsync(BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountConfirmedByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BookingSlotId>> GetConfirmedSlotIdsByClientAsync(TenantId tenantId, BookingClientId clientId, CancellationToken ct) => Task.FromResult<IReadOnlyList<BookingSlotId>>([]);
        public Task<IReadOnlyDictionary<BookingClientId, IReadOnlyList<BookingSlotId>>> GetActiveSlotIdsByClientsAsync(TenantId tenantId, IReadOnlyCollection<BookingClientId> clientIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Booking>> GetBySlotAsync(TenantId tenantId, BookingSlotId slotId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class FakeClients : IClientRepository
    {
        public List<Client> Added { get; } = [];

        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => Task.FromResult<Client?>(null);
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => Task.FromResult<IReadOnlyList<Client>>([]);

        public Task AddAsync(Client client, CancellationToken ct)
        {
            Added.Add(client);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        public Task<Client?> FindAsync(CrmClientId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<CrmClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<Client>>([]);
        public Task<IReadOnlyList<Client>> GetByGuardianAcrossTenantsAsync(PlatformActorId guardian, CancellationToken cancellationToken)
            => throw new NotImplementedException();

        public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken ct) => Task.FromResult<IReadOnlyList<Client>>([]);
    }

    // ADR-0017 — an order store beside the payment store, because a settlement row is now reached
    // through its order and the reschedule read (GetPaymentStatusByOrderIdQuery) resolves by subject.
    private sealed class FakeOrders : IOrderRepository
    {

        public List<Order> Store { get; } = [];

        public Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(Store.FirstOrDefault(o => o.Id == id && o.TenantId == tenantId));
        public Task<Order?> FindBySubjectRefAsync(TenantId tenantId, string subjectRef, CancellationToken ct)
            => Task.FromResult(Store.FirstOrDefault(o => o.TenantId == tenantId && o.SubjectRefs.Contains(subjectRef)));
        public Task<IReadOnlyList<Order>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Order>>([]);

        public Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<Order>>(Store.Where(o => o.TenantId == tenantId).ToList());

        public Task<IReadOnlyList<Order>> GetUnattemptedAsync(
            DateTimeOffset createdBefore, IReadOnlyList<string> subjectPrefixes, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Order>>([]);

        public Task<IReadOnlyList<Order>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Order>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<Order>> GetByPayeeAsync(ConnectionOwner payee, CancellationToken ct)
            => throw new NotSupportedException();

        public Task AddAsync(Order order, CancellationToken ct) { Store.Add(order); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePayments : IPaymentRepository
    {
        public void DiscardUnsaved() => throw new NotSupportedException();

        private readonly Dictionary<(TenantId, string), Payment> _byOrderId = [];

        // #5053 — this fake does not exercise the monobank invoice sweep; an empty span is the honest answer.
        public Task<IReadOnlyList<Payment>> GetStuckMonobankInvoicesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Payment>>([]);
        public Task<IReadOnlyList<Payment>> GetStuckTerminalChargesAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Payment>>([]);
        // #6425 — Refund-kind sibling; unused by this fixture's tests.
        public Task<IReadOnlyList<Payment>> GetStuckTerminalRefundsAsync(DateTimeOffset createdBefore, DateTimeOffset createdNotBefore, int take, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Payment>>([]);
        public List<Payment> Added { get; } = [];
        public FakeOrders Orders { get; } = new();

        public Payment Seeded(TenantId tenantId, string orderId) => _byOrderId[(tenantId, orderId)];

        public void Seed(TenantId tenantId, string orderId, PaymentStatus status, long amountKopecks, PaymentProvider? provider = null)
        {
            var clientId = PaymentClientId.ForCrmClient(Guid.NewGuid());
            var order = Order.Create(tenantId, ConnectionOwner.Studio(tenantId), clientId, orderId, amountKopecks, "seed", DateTimeOffset.UtcNow);
            Orders.Store.Add(order);
            var payment = Payment.Create(tenantId, order.Id, clientId, orderId, amountKopecks, "seed", provider: provider);
            if (status is PaymentStatus.Completed)
                payment.MarkCompleted("seed-callback", DateTimeOffset.UtcNow);
            else if (status is PaymentStatus.Accepted)
                payment.Accept("cash", DateTimeOffset.UtcNow);
            _byOrderId[(tenantId, orderId)] = payment;
        }

        public Task<Payment?> FindAsync(PaymentId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(_byOrderId.Values.Concat(Added).FirstOrDefault(p => p.Id == id && p.TenantId == tenantId));

        public Task<Payment?> FindByProviderOrderRefAsync(TenantId tenantId, string providerOrderRef, CancellationToken ct)
        {
            _byOrderId.TryGetValue((tenantId, providerOrderRef), out var payment);
            if (payment is null)
                payment = Added.FirstOrDefault(p => p.TenantId == tenantId && p.ProviderOrderRef == providerOrderRef);
            return Task.FromResult(payment);
        }

        public Task<IReadOnlyList<Payment>> GetByOrderAsync(OrderId orderId, TenantId tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<Payment>>(
                _byOrderId.Values.Concat(Added).Where(p => p.TenantId == tenantId && p.OrderId == orderId).ToList());

        public Task<Payment?> FindByMonobankInvoiceIdAsync(MonobankInvoiceId invoiceId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetByTenantAsync(TenantId tenantId, PaymentStatus? status, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetByTenantInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetStalePendingAsync(DateTimeOffset createdBefore, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetReminderCandidatesAsync(DateTimeOffset createdBefore, DateTimeOffset expiredNotBefore, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetRefundOwedAsync(int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetLapsedFailuresAsync(DateTimeOffset failedBefore, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<Payment?> FindUnconfirmedRefundOfAsync(TenantId tenantId, PaymentId originalId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetStuckRefundsAsync(DateTimeOffset createdBefore, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetByClientAsync(PaymentClientId clientId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Payment>> GetByPayeeInWindowAsync(ConnectionOwner payee, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAsync(TenantId tenantId, PaymentStatus? status, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountByTenantAndProviderAsync(TenantId tenantId, PaymentProvider provider, PaymentStatus? status, CancellationToken ct) => throw new NotSupportedException();
        // #4544 — answered from the store rather than a flat zero: a fake that always says "nothing is in
        // flight" silently disarms the INV-PAY-012 guard for every test that uses it.
        public Task<int> CountBlockingPendingForPayeeAsync(ConnectionOwner payee, PaymentProvider provider, bool credentialProven, CancellationToken ct)
            => Task.FromResult(_byOrderId.Values.Count(p => p.Provider == provider && p.Status == PaymentStatus.Pending
               && (credentialProven || p.MonobankInvoiceId is not null || p.PosOperationToken is not null
       || p.Kind == SettlementKind.Refund)));

        public Task AddAsync(Payment payment, CancellationToken ct)
        {
            Added.Add(payment);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;

        // #4612 — the fake commits for real, so it answers true. The FALSE path (the order-id index
        // refusing a concurrent duplicate) is a PostgreSQL fact and is proved against a real database,
        // not here; a fake that could return false on demand would only ever prove the handler reads
        // the bool it was handed.
        public Task<bool> TrySaveChangesAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> TrySaveConcurrentlyAsync(Payment payment, CancellationToken ct) => Task.FromResult(true);
        public Task<bool> TrySaveConcurrentlyAsync(IReadOnlyCollection<Payment> payments, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class ThrowingInstructors : IStudioInstructorRepository
    {
        public Task<StudioInstructor?> FindAsync(StudioInstructorId id, TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<StudioInstructorId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class NullHalls : IHallRepository
    {
        public Task<Hall?> FindAsync(HallId id, TenantId tenantId, CancellationToken ct) => Task.FromResult<Hall?>(null);
        public Task<IReadOnlyList<Hall>> GetByTenantAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteAsync(Hall hall, CancellationToken ct) => throw new NotSupportedException();
    }
}
