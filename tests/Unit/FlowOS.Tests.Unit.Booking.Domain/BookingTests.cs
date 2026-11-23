using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

public sealed class BookingTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FixedSlotStart = FixedNow.AddHours(1);

    [Fact]
    public void Create_WhenTenantSuspended_ThrowsTenantSuspended()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow));

        Assert.Equal("tenant.suspended", ex.Message);
    }

    // #3745 — the tenant's booking-acceptance gate. A caller that resolved the gate as closed must be
    // refused regardless of every other guard — mirrors the tenantSuspended test above.
    [Fact]
    public void Create_WhenTenantBookingClosed_ThrowsBookingNotOpen()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, tenantBookingClosed: true));

        Assert.Equal("tenant.booking_not_open", ex.Message);
    }

    // Control: a caller that never resolves the gate (every pre-#3745 call site) must keep booking
    // exactly as before — the trailing default must not silently start refusing everyone.
    [Fact]
    public void Create_WhenTenantBookingClosedOmitted_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // #4787 — reverses #3665's "registration is deliberately NOT gated on confirmation": booking now is.
    // Mirrors the tenantBookingClosed test above.
    [Fact]
    public void Create_WhenBookerEmailNotConfirmed_ThrowsEmailNotConfirmed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerEmailNotConfirmed: true));

        Assert.Equal("booking.email_not_confirmed", ex.Message);
    }

    // Control: a caller that never resolves the fact (every pre-#4787 call site) must keep booking exactly
    // as before — the trailing default must not silently start refusing everyone.
    [Fact]
    public void Create_WhenBookerEmailNotConfirmedOmitted_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // #5317 — a verified phone satisfies the email gate. Since DEC-116 (ruling 3 is DEC-117's)/DEC-121 (its SMS-only ruling 2 is DEC-122's) the phone is the account
    // KEY and the email collected after the code is optional recovery, so an unproven backup address must
    // not refuse a person whose number is proven.
    [Fact]
    public void Create_WhenBookerEmailNotConfirmedButPhoneVerified_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: true);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // #5317 control, and it is the half that keeps the gate a gate: with NEITHER channel proven the
    // refusal must stand. Without this the test above would pass just as well against a deleted guard.
    [Fact]
    public void Create_WhenBookerEmailNotConfirmedAndNoVerifiedPhone_StillThrowsEmailNotConfirmed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: false));

        Assert.Equal("booking.email_not_confirmed", ex.Message);
    }

    // #5317 — the escape is scoped to the EMAIL gate and must not leak into the phone one. A verified
    // phone with the phone gate switched on is a contradiction the caller should never produce, but if it
    // ever does, the phone gate's own refusal is the one that must survive: these are two different facts
    // (`bookerPhoneNotConfirmed` folds in the host's switch; `bookerHasVerifiedPhone` does not), and
    // collapsing them is exactly the bug this issue is fixing in the other direction.
    [Fact]
    public void Create_WhenPhoneGateRefusesButHasVerifiedPhone_StillThrowsPhoneNotConfirmed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerPhoneNotConfirmed: true, bookerHasVerifiedPhone: true));

        Assert.Equal("booking.phone_not_confirmed", ex.Message);
    }

    // #4788 — the phone gate, the same shape as the email one. Its own error key, deliberately: the two
    // refusals send the person to two different places, and one merged "contact not verified" would tell
    // them neither.
    [Fact]
    public void Create_WhenBookerPhoneNotConfirmed_ThrowsPhoneNotConfirmed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerPhoneNotConfirmed: true));

        Assert.Equal("booking.phone_not_confirmed", ex.Message);
    }

    // Control, and it carries more weight here than for email: the phone gate ships SWITCHED OFF, so
    // every caller in the product passes the default today. If the default refused, the omitted case
    // would take the whole product's booking down rather than gate anything.
    [Fact]
    public void Create_WhenBookerPhoneNotConfirmedOmitted_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // The two gates are independent: a confirmed email does not excuse an unverified phone, and the
    // refusal names the phone rather than falling through to the email message.
    [Fact]
    public void Create_WhenEmailConfirmedButPhoneNot_ThrowsPhoneNotConfirmed()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerEmailNotConfirmed: false, bookerPhoneNotConfirmed: true));

        Assert.Equal("booking.phone_not_confirmed", ex.Message);
    }

    // #3006 — the teacher of a class cannot take a seat in it. The scenario that proved this hole runs
    // against a real database and is therefore RequiresContainer, which the fast and ci gates skip — so
    // without this test the rule would be unguarded in every run that actually gates a merge.
    [Fact]
    public void Create_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: true, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    // A refusal that also turns away everyone else is a worse defect than the one being fixed, and it
    // would pass a suite that only ever asserts the refusal.
    [Fact]
    public void Create_WhenBookerIsNotSlotInstructor_CreatesTheBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    [Fact]
    public void Create_WithNoAttribution_LeavesAttributionNull()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Null(booking.Attribution);
    }

    [Fact]
    public void Create_WithAttribution_AttachesItToTheBooking()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring-sale", null, null, null);

        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, attribution: attribution);

        Assert.Equal(attribution, booking.Attribution);
    }

    // First-touch is captured once client-side (wwwroot/js/attribution.js) and, from that point on,
    // travels with the record unmodified — there is no method on Booking that can change it after
    // Create, so a later lifecycle transition (Confirm/Cancel) can never overwrite the first-touch
    // value with anything from a later visit.
    [Fact]
    public void Attribution_IsUnaffectedByLaterLifecycleTransitions()
    {
        var attribution = AttributionInfo.Capture("google", "cpc", "spring-sale", null, null, null);
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, attribution: attribution);

        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        booking.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(2), TimeSpan.FromMinutes(30), "client.cancel");

        Assert.Equal(attribution, booking.Attribution);
    }

    [Fact]
    public void Confirm_WhenNoCapacity_ThrowsClassIsFull()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(remainingCapacity: 0, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("booking.class_is_full", ex.Message);
    }

    [Fact]
    public void Confirm_WhenDuplicateActiveBooking_ThrowsDuplicateError()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Confirm(remainingCapacity: 2, duplicateActiveBooking: true, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    [Fact]
    public void Cancel_WhenOutsideWindow_ThrowsCancellationWindowExpired()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var classStart = DateTimeOffset.UtcNow.AddHours(2);
        var now = classStart.AddMinutes(-10);
        var window = TimeSpan.FromMinutes(30);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.Cancel(now, classStart, window, "client.cancel"));

        Assert.Equal("booking.cancellation_window_expired", ex.Message);
    }

    private static readonly DateTimeOffset LateCancelBookedAt = new(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LateCancelClassStart = LateCancelBookedAt.AddHours(3);

    // DEC-274 item 2 (#7474) — after the window the participant's own cancellation goes through while the class
    // has not begun, and the event says the payment is kept.
    [Fact]
    public void Cancel_AfterTheWindow_WhenAllowed_Succeeds_AndTheEventSaysWithoutRefund()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: LateCancelClassStart, nowUtc: LateCancelBookedAt);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var now = LateCancelClassStart.AddMinutes(-10);

        booking.Cancel(now, LateCancelClassStart, TimeSpan.FromMinutes(30), "client_request", allowAfterWindowWithoutRefund: true);

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().Single();
        Assert.True(cancelled.WithoutRefund);
        Assert.Equal("client_request", cancelled.ReasonCode);
    }

    [Fact]
    public void Cancel_InsideTheWindow_IsAPlainCancellation_EvenWhenAfterTheWindowIsAllowed()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: LateCancelClassStart, nowUtc: LateCancelBookedAt);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        booking.Cancel(LateCancelBookedAt, LateCancelClassStart, TimeSpan.FromMinutes(30), "client_request", allowAfterWindowWithoutRefund: true);

        Assert.False(booking.DomainEvents.OfType<BookingCancelled>().Single().WithoutRefund);
    }

    [Fact]
    public void Cancel_AfterTheWindow_WhenAllowed_IsStillRefusedOnceTheClassHasBegun()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: LateCancelClassStart, nowUtc: LateCancelBookedAt);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            booking.Cancel(LateCancelClassStart.AddMinutes(1), LateCancelClassStart, TimeSpan.FromMinutes(30), "client_request", allowAfterWindowWithoutRefund: true));

        Assert.Equal("booking.class_already_started", ex.Message);
        Assert.NotEqual(BookingStatus.Cancelled, booking.Status);
    }

    // #3485 — BookingConfirmed carries ClientId, SlotId and MembershipId so a consumer never has to load
    // the aggregate back to understand its own event. Asserted HERE, in Booking's own suite, because that
    // is where the fields' agreement with the aggregate belongs: a component test can only see them
    // AFTER they have travelled, and would report a field silently filled from the wrong place as a pass.
    // Raised by Tesseract's review of PR #3486.
    [Fact]
    public void BookingConfirmed_CarriesTheBookingsOwnFacts()
    {
        var tenantId = TenantId.New();
        var clientId = ClientId.New();
        var slotId = SlotId.New();
        var membershipId = Guid.NewGuid();

        var booking = BookingAggregate.Create(
            tenantId, clientId, slotId, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            membershipId: membershipId);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var confirmed = booking.DomainEvents.OfType<BookingConfirmed>().Single();
        Assert.Equal(tenantId, confirmed.TenantId);
        Assert.Equal(booking.Id, confirmed.BookingId);
        Assert.Equal(clientId, confirmed.ClientId);
        Assert.Equal(slotId, confirmed.SlotId);
        Assert.Equal(membershipId, confirmed.MembershipId);
    }

    // #3674 — IsTrial must ride the event, or a consumer deciding whether a confirmed booking owes money
    // cannot see it at all: OrderOnBookingConfirmedHandler billed the slot's full price on a trial booking
    // because the field simply did not exist in BookingConfirmed. The control is the same booking made
    // WITHOUT trialRequested — IsTrial must come back false there, or a fix that hardcoded `true` would
    // pass the first half of this test for the wrong reason.
    [Fact]
    public void BookingConfirmed_CarriesIsTrial()
    {
        var trial = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow, trialRequested: true, slotIsRegularClass: true);
        trial.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        Assert.True(trial.DomainEvents.OfType<BookingConfirmed>().Single().IsTrial);

        var ordinary = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, trialRequested: false);
        ordinary.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        Assert.False(ordinary.DomainEvents.OfType<BookingConfirmed>().Single().IsTrial);
    }

    // The membership-covered case is what the order consumer branches on, so the ABSENCE has to be
    // carried just as faithfully as the presence: a null that arrived as an empty Guid would provision a
    // debt for a visit a membership already paid for.
    [Fact]
    public void BookingConfirmed_CarriesNoMembership_WhenNoneCoversIt()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Null(booking.DomainEvents.OfType<BookingConfirmed>().Single().MembershipId);
    }

    [Fact]
    public void Lifecycle_EmitsCreatedConfirmedCancelledEvents()
    {
        var tenantId = TenantId.New();
        var booking = BookingAggregate.Create(tenantId, ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var classStart = DateTimeOffset.UtcNow.AddHours(4);
        var now = classStart.AddHours(-1);
        booking.Cancel(now, classStart, TimeSpan.FromMinutes(30), "client.cancel");

        Assert.NotNull(booking.DomainEvents.OfType<BookingCreated>().SingleOrDefault());
        Assert.NotNull(booking.DomainEvents.OfType<BookingConfirmed>().SingleOrDefault());
        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().SingleOrDefault();
        Assert.NotNull(cancelled);
        Assert.Equal(tenantId, cancelled!.TenantId);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    // #2559 — the cancellation must say WHICH SEAT freed up and WHOSE it was.
    //
    // It did not, and that is why the waitlist behind that seat was never offered it: `BookingCancelled`
    // carried a booking id and a reason, and nothing else, so there was nothing an answer could have been
    // about. Its sibling `BookingCreated` has carried both from the start — one aggregate, two events,
    // quietly diverged.
    //
    // The test above could not see it. It asserted the event EXISTS and names its tenant, which was true
    // the whole time the feature was broken. An event's poverty is invisible until somebody tries to
    // answer it.
    [Fact]
    public void Cancel_NamesTheSeatThatFreedUp_SoTheQueueCanBeOffered()
    {
        var clientId = ClientId.New();
        var slotId = SlotId.New();
        var booking = BookingAggregate.Create(TenantId.New(), clientId, slotId, tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);
        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var classStart = DateTimeOffset.UtcNow.AddHours(4);
        booking.Cancel(classStart.AddHours(-1), classStart, TimeSpan.FromMinutes(30), "client.cancel");

        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().Single();
        Assert.Equal(slotId, cancelled.SlotId);
        Assert.Equal(clientId, cancelled.ClientId);
    }

    // ── #3067 — a class that has begun cannot be joined ───────────────────
    //
    // The rule existed as ScheduleSlot.IsBookableAt (#2805), whose comment claimed "every booking entry
    // point asks it". It was asked by 3 of 7. The in-app EventDetail path asked nothing, so a booking on a
    // class that had already happened was created AND confirmed. A rule in a predicate is a rule each
    // caller may quietly skip; these pin it where it cannot be skipped.

    [Fact]
    public void Create_WhenClassAlreadyStarted_ThrowsClassAlreadyStarted()
    {
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: now.AddHours(-1), nowUtc: now));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    // The boundary is the whole rule: `>=`, not `>`. Booking at the exact start instant is joining
    // something already under way, and an inclusive bound leaves no tick for a race to slip through.
    [Fact]
    public void Create_AtTheExactStartInstant_IsRefused()
    {
        var start = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: start));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    // A refusal that also turns away everyone else is a worse defect than the one being fixed, and it would
    // pass a suite that only ever asserts the refusal. One second is enough — the rule is about order, not
    // about a comfortable margin.
    [Fact]
    public void Create_OneSecondBeforeTheClassStarts_StillBooks()
    {
        var start = DateTimeOffset.UtcNow;

        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: start, nowUtc: start.AddSeconds(-1));

        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // ── #4343 — a slot that is not BookingOpen cannot be booked ───────────
    //
    // The STATUS half of ScheduleSlot.IsBookableAt (Status == BookingOpen), the sibling #3067 above left
    // as a predicate. The in-app EventDetail path asked nothing, so a booking was created AND CONFIRMED on
    // a Cancelled or Draft slot. This pins it where it cannot be skipped, same shape as #3067's tests.

    [Fact]
    public void Create_WhenSlotStatusIsNotBookingOpen_ThrowsSlotNotOpenForBooking()
    {
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: false, slotStartUtc: now.AddHours(1), nowUtc: now));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    // The refusal fires even for a slot whose start is still safely in the future — status is checked
    // independently of time, not as a symptom of it.
    [Fact]
    public void Create_WhenSlotStatusIsNotBookingOpen_RefusesRegardlessOfHowFarAwayTheClassIs()
    {
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: false, slotStartUtc: now.AddDays(30), nowUtc: now));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    // `nowUtc` is now the stamp as well as the comparison input. If it were ignored for stamping, a test
    // clock would drift from the guard it feeds and the two would disagree about the same instant.
    [Fact]
    public void Create_StampsRequestedAtFromTheSuppliedClock_NotTheWallClock()
    {
        var now = DateTimeOffset.UtcNow.AddDays(-3);

        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: now.AddHours(1), nowUtc: now);

        Assert.Equal(now, booking.RequestedAtUtc);
    }

    // #3249 — a newcomer (no prior confirmed booking in the discipline) claiming a trial gets it recorded
    // and the claim announced.
    [Fact]
    public void Create_WhenTrialRequestedAndEligible_RecordsTrialAndRaisesTrialClassClaimed()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            trialRequested: true, hasPriorConfirmedBookingInDiscipline: false, slotIsRegularClass: true);

        Assert.True(booking.IsTrial);
        Assert.False(booking.IsDiscountedTrial);
        Assert.Single(booking.DomainEvents.OfType<TrialClassClaimed>());
        Assert.Single(booking.DomainEvents.OfType<BookingCreated>());
    }

    // #3643 (Feature B) — a Discounted-mode claim is still a trial (the once-per-newcomer/discipline
    // guards must keep applying), but it records the distinct fact so billing does not read it as free.
    [Fact]
    public void Create_WhenTrialRequestedAsDiscounted_RecordsIsDiscountedTrial()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            trialRequested: true, hasPriorConfirmedBookingInDiscipline: false, trialIsDiscounted: true, slotIsRegularClass: true);

        Assert.True(booking.IsTrial);
        Assert.True(booking.IsDiscountedTrial);
        var claimed = Assert.Single(booking.DomainEvents.OfType<TrialClassClaimed>());
        Assert.True(claimed.IsDiscountedTrial);
        var confirmed = booking;
        confirmed.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var raised = Assert.Single(confirmed.DomainEvents.OfType<BookingConfirmed>());
        Assert.True(raised.IsTrial);
        Assert.True(raised.IsDiscountedTrial);
    }

    // Defensive: a caller cannot mark a non-trial booking discounted. The two facts arrive as independent
    // booleans from the Web composition, so this aggregate is the one place that can refuse the mismatch.
    [Fact]
    public void Create_WhenDiscountedButNotTrialRequested_ThrowsDiscountedFlagWithoutTrial()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
                trialRequested: false, trialIsDiscounted: true));

        Assert.Equal("trial.discounted_flag_without_trial", ex.Message);
    }

    // The eligibility invariant, enforced in the aggregate so no caller can bypass it: a prior CONFIRMED
    // booking in the discipline disqualifies a trial (owner ruling — one trial per discipline).
    // #11190 (owner 22.11) — the trial price is for an ordinary group class (ScheduleEventType.Class) only. Booking cannot reference Scheduling, so the caller reports whether the slot is one; a trial asked for on anything else,
    // or without saying so, is refused whatever the caller's own lookup answered.
    [Fact]
    public void Create_WhenTrialRequestedOnASlotThatIsNotAnOrdinaryClass_ThrowsNotEligibleForEventType()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow,
            trialRequested: true, hasPriorConfirmedBookingInDiscipline: false, slotIsRegularClass: false));

        Assert.Equal("trial.not_eligible_for_event_type", ex.Message);
    }

    [Fact]
    public void Create_WhenTrialRequestedWithoutSayingTheSlotIsAClass_IsRefusedToo_TheFactDefaultsToTheSafeSide()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow,
            trialRequested: true));

        Assert.Equal("trial.not_eligible_for_event_type", ex.Message);
    }

    [Fact]
    public void Create_WithNoTrial_IsUnaffectedByTheSlotKind()
    {
        var booking = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow, slotIsRegularClass: false);

        Assert.False(booking.IsTrial);
    }

    [Fact]
    public void Create_WhenTrialRequestedButPriorConfirmedInDiscipline_ThrowsNotEligible()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
                tenantSuspended: false, bookerIsSlotInstructor: false,
                slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
                trialRequested: true, hasPriorConfirmedBookingInDiscipline: true, slotIsRegularClass: true));

        Assert.Equal("trial.not_eligible_for_discipline", ex.Message);
    }

    // The default path is unchanged and fails closed: a booking made without requesting a trial is a
    // normal, chargeable booking, never a trial — even for a first-timer in the discipline.
    [Fact]
    public void Create_WhenTrialNotRequested_IsNotATrial_EvenWithNoPriorBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            hasPriorConfirmedBookingInDiscipline: false);

        Assert.False(booking.IsTrial);
        Assert.Empty(booking.DomainEvents.OfType<TrialClassClaimed>());
    }

    // DEC-119 — the backward-compatible facade: every tenant-scoped booking (the only kind that
    // existed before #5158) must keep returning the exact same TenantId/ClientId it always did,
    // through the exact same non-nullable, non-throwing properties every existing consumer reads.
    [Fact]
    public void Create_TenantScoped_TenantIdAndClientIdMatchWhatWasPassedIn()
    {
        var tenantId = TenantId.New();
        var clientId = ClientId.New();

        var booking = BookingAggregate.Create(tenantId, clientId, SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Equal(tenantId, booking.TenantId);
        Assert.Equal(clientId, booking.ClientId);
        Assert.Equal(BookingSubjectKind.Client, booking.Subject.Kind);
    }

    // #6212 — the unauthenticated-visitor caller shape (#6211): Create() takes a bare ClientId and never a
    // PlatformActorId, so it already accepts a Subject built from a Client this same flow just minted as
    // CRM-only/unlinked (#6213) — the aggregate has no way to observe LinkedActorId at all. This locks that
    // in as the caller shape the new flow actually uses: OTP-verified phone in place of a signed-in
    // FlowOSUser's confirmed email (the #5317 escape), and the same capacity/duplicate invariants applied
    // through Confirm exactly as for any authenticated caller.
    [Fact]
    public void Create_ForAFreshlyMintedUnlinkedClient_WithVerifiedPhoneInPlaceOfConfirmedEmail_CreatesTheBooking()
    {
        var freshlyMintedClientId = ClientId.New();

        var booking = BookingAggregate.Create(
            TenantId.New(), freshlyMintedClientId, SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: true);

        Assert.Equal(BookingSubjectKind.Client, booking.Subject.Kind);
        Assert.Equal(freshlyMintedClientId, booking.ClientId);

        booking.Confirm(remainingCapacity: 1, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    // Control for the test above: the same caller shape must still observe capacity and duplicate-booking
    // exactly as an authenticated caller would — nothing about an unlinked Client's Subject loosens either
    // guard.
    [Fact]
    public void Create_ForAFreshlyMintedUnlinkedClient_StillRefusesOnNoCapacityOrDuplicateBooking()
    {
        var noCapacity = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: true);
        var noCapacityEx = Assert.Throws<InvalidOperationException>(
            () => noCapacity.Confirm(remainingCapacity: 0, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));
        Assert.Equal("booking.class_is_full", noCapacityEx.Message);

        var duplicate = BookingAggregate.Create(
            TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow,
            bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: true);
        var duplicateEx = Assert.Throws<InvalidOperationException>(
            () => duplicate.Confirm(remainingCapacity: 1, duplicateActiveBooking: true, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));
        Assert.Equal("booking.duplicate_active_booking", duplicateEx.Message);
    }

    // DEC-119/#5158 — the venue-less counterpart. No tenant, no CRM client: the aggregate must accept
    // a PlatformActorId subject with a null tenant, and its own TenantId/ClientId legacy accessors —
    // reachable only by code that has not been updated for the venue-less case — must throw rather
    // than fabricate a value, so a bug that forgets to check IsVenueLess fails loudly instead of
    // silently mis-scoping data.
    [Fact]
    public void CreateForVenuelessEvent_HasNoTenant_AndLegacyAccessorsThrow()
    {
        var actorId = PlatformActorId.New();

        var booking = BookingAggregate.CreateForVenuelessEvent(actorId, SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        Assert.Null(booking.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.Subject.Kind);
        Assert.Equal(actorId, booking.Subject.AsPlatformActorId());
        Assert.Throws<InvalidOperationException>(() => booking.TenantId);
        Assert.Throws<InvalidOperationException>(() => booking.ClientId);

        var created = booking.DomainEvents.OfType<BookingCreated>().Single();
        Assert.Null(created.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, created.Subject.Kind);
        Assert.Throws<InvalidOperationException>(() => created.TenantId);
        Assert.Throws<InvalidOperationException>(() => created.ClientId);
    }

    [Fact]
    public void CreateForVenuelessEvent_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
                bookerIsSlotInstructor: true, slotStatusIsBookingOpen: true,
                slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    [Fact]
    public void CreateForVenuelessEvent_WhenClassAlreadyStarted_ThrowsClassAlreadyStarted()
    {
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
                bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: now, nowUtc: now));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    // Confirm/Cancel must not go through the throwing legacy TenantId/ClientId properties
    // internally — a venue-less booking's own lifecycle methods would break on its own state.
    [Fact]
    public void ConfirmAndCancel_OnAVenuelessBooking_DoNotThrow()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));
        var confirmed = booking.DomainEvents.OfType<BookingConfirmed>().Single();
        Assert.Null(confirmed.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, confirmed.Subject.Kind);

        booking.Cancel(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), TimeSpan.Zero, "client_requested");
        var cancelled = booking.DomainEvents.OfType<BookingCancelled>().Single();
        Assert.Null(cancelled.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, cancelled.Subject.Kind);
    }

    // #7480 / DEC-276 items 2–4 — a booking of a practitioner's slot that sits in a studio's LEASED hall:
    // the subject is the student's PlatformActor (no studio CRM Client), yet the booking keeps the tenant
    // of the PLACE. The third combination DEC-276 opens over DEC-119's single axis.
    [Fact]
    public void CreateForActorOnTenantSlot_KeepsTheTenantOfPlace_WithAnActorSubject_AndClientIdThrows()
    {
        var actorId = PlatformActorId.New();
        var tenantOfPlace = TenantId.New();

        var booking = BookingAggregate.CreateForActorOnTenantSlot(actorId, tenantOfPlace, SlotId.New(),
            slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        Assert.Equal(tenantOfPlace, booking.TenantIdOrNull);
        Assert.Equal(tenantOfPlace, booking.TenantId);
        Assert.Equal(BookingSubjectKind.PlatformActor, booking.Subject.Kind);
        Assert.Equal(actorId, booking.Subject.AsPlatformActorId());
        Assert.Throws<InvalidOperationException>(() => booking.ClientId);
    }

    // The tenant of the place rides onto the creation event (so the studio's own tenant-scoped machinery
    // — the hall's day, the outbox tenant stamp — sees it) while the subject stays the actor.
    [Fact]
    public void CreateForActorOnTenantSlot_RaisesBookingCreated_WithTheTenantOfPlaceAndTheActorSubject()
    {
        var actorId = PlatformActorId.New();
        var tenantOfPlace = TenantId.New();

        var booking = BookingAggregate.CreateForActorOnTenantSlot(actorId, tenantOfPlace, SlotId.New(),
            slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        var created = booking.DomainEvents.OfType<BookingCreated>().Single();
        Assert.Equal(tenantOfPlace, created.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, created.Subject.Kind);
        Assert.Equal(actorId, created.Subject.AsPlatformActorId());
    }

    // The owner-kind guard DEC-276 rests on: an actor subject is legitimate here ONLY because a
    // practitioner owns the slot. A studio-owned slot must mint a Client through Create(); routing its
    // booking to an actor subject would be the CRM-capture DEC-276 forbids, inverted.
    [Fact]
    public void CreateForActorOnTenantSlot_WhenSlotOwnerIsNotPractitioner_ThrowsActorSubjectRequiresPractitionerSlot()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForActorOnTenantSlot(PlatformActorId.New(), TenantId.New(), SlotId.New(),
                slotOwnerIsPractitioner: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: FixedSlotStart, nowUtc: FixedNow));

        Assert.Equal("booking.actor_subject_requires_practitioner_slot", ex.Message);
    }

    // The universal slot guards (shared with the venue-less factory) still hold for the leased-hall case.
    [Fact]
    public void CreateForActorOnTenantSlot_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForActorOnTenantSlot(PlatformActorId.New(), TenantId.New(), SlotId.New(),
                slotOwnerIsPractitioner: true, bookerIsSlotInstructor: true, slotStatusIsBookingOpen: true,
                slotStartUtc: FixedSlotStart, nowUtc: FixedNow));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    [Fact]
    public void CreateForActorOnTenantSlot_WhenClassAlreadyStarted_ThrowsClassAlreadyStarted()
    {
        var now = FixedNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForActorOnTenantSlot(PlatformActorId.New(), TenantId.New(), SlotId.New(),
                slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
                slotStartUtc: now, nowUtc: now));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    [Fact]
    public void CreateForActorOnTenantSlot_WhenSlotStatusIsNotBookingOpen_ThrowsSlotNotOpenForBooking()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            BookingAggregate.CreateForActorOnTenantSlot(PlatformActorId.New(), TenantId.New(), SlotId.New(),
                slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: false,
                slotStartUtc: FixedSlotStart, nowUtc: FixedNow));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    // #6092, DEC-137 §4 — the account-merge re-point step.
    [Fact]
    public void MoveSubjectToActor_OnAVenuelessBooking_ReassignsSubjectAndRaisesEvent()
    {
        var retiredActorId = PlatformActorId.New();
        var survivorActorId = PlatformActorId.New();
        var booking = BookingAggregate.CreateForVenuelessEvent(retiredActorId, SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        booking.MoveSubjectToActor(survivorActorId, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(BookingSubjectKind.PlatformActor, booking.SubjectKind);
        Assert.Equal(survivorActorId, booking.Subject.AsPlatformActorId());
        var reassigned = booking.DomainEvents.OfType<BookingSubjectReassignedOnMerge>().Single();
        Assert.Equal(booking.Id, reassigned.BookingId);
        Assert.Equal(survivorActorId, reassigned.SurvivorActorId);
        Assert.Equal(retiredActorId, reassigned.RetiredActorId);
    }

    [Fact]
    public void MoveSubjectToActor_OnAClientSubjectBooking_ThrowsSubjectNotPlatformActor()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.MoveSubjectToActor(PlatformActorId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("booking.subject_not_platform_actor", ex.Message);
    }

    // #6311 — a venue-less booking is cancelled by the owner of its slot, and only by them. Booking cannot
    // see Scheduling, so the caller reports the owner and the aggregate decides.
    private static BookingAggregate AVenuelessBooking(PlatformActorId participant) =>
        BookingAggregate.CreateForVenuelessEvent(participant, SlotId.New(),
            bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddDays(3), nowUtc: DateTimeOffset.UtcNow);

    [Fact]
    public void CancelAsSlotOwner_ByTheOwner_CancelsAndRaisesBookingCancelledWithNoTenant()
    {
        var owner = PlatformActorId.New();
        var booking = AVenuelessBooking(PlatformActorId.New());
        var now = DateTimeOffset.UtcNow;

        booking.CancelAsSlotOwner(owner, owner, now, now.AddDays(3), TimeSpan.FromHours(4), "slot_owner_cancelled");

        Assert.Equal(BookingStatus.Cancelled, booking.Status);
        var cancelled = Assert.Single(booking.DomainEvents.OfType<BookingCancelled>());
        Assert.Null(cancelled.TenantIdOrNull);
        Assert.Equal("slot_owner_cancelled", booking.CancellationReasonCode);
        Assert.Equal("other", cancelled.ReasonCode);
    }

    [Fact]
    public void CancelAsSlotOwner_ByAnActorWhoDoesNotOwnTheSlot_IsRefused_AndNothingChanges()
    {
        var booking = AVenuelessBooking(PlatformActorId.New());
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelAsSlotOwner(
            PlatformActorId.New(), PlatformActorId.New(), now, now.AddDays(3), TimeSpan.FromHours(4), "x"));

        Assert.Equal("booking.cancel_not_slot_owner", ex.Message);
        Assert.NotEqual(BookingStatus.Cancelled, booking.Status);
    }

    // A slot with no practitioner owner (a studio's, or one that vanished) reports null — nobody is its owner.
    [Fact]
    public void CancelAsSlotOwner_WhenTheSlotHasNoOwner_IsRefused()
    {
        var booking = AVenuelessBooking(PlatformActorId.New());
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() => booking.CancelAsSlotOwner(
            PlatformActorId.New(), slotOwnerActorId: null, now, now.AddDays(3), TimeSpan.FromHours(4), "x"));

        Assert.Equal("booking.cancel_not_slot_owner", ex.Message);
    }

    [Fact]
    public void CancelAsSlotOwner_OnAStudioBooking_IsRefused_EvenForTheNamedOwner()
    {
        var owner = PlatformActorId.New();
        var studioBooking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(),
            tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: DateTimeOffset.UtcNow.AddDays(3), nowUtc: DateTimeOffset.UtcNow);
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() => studioBooking.CancelAsSlotOwner(
            owner, owner, now, now.AddDays(3), TimeSpan.FromHours(4), "x"));

        Assert.Equal("booking.not_venueless", ex.Message);
    }

    // The window is the teacher's own: the same instant is refused under a wide window and accepted under a
    // narrow one, which is what tells "the passed window decides" from "some window was applied".
    [Theory]
    [InlineData(4, true)]
    [InlineData(48, false)]
    public void CancelAsSlotOwner_AppliesThePassedWindow(int windowHours, bool cancels)
    {
        var owner = PlatformActorId.New();
        var booking = AVenuelessBooking(PlatformActorId.New());
        var now = DateTimeOffset.UtcNow;
        var classStart = now.AddHours(20);

        if (cancels)
        {
            booking.CancelAsSlotOwner(owner, owner, now, classStart, TimeSpan.FromHours(windowHours), "x");
            Assert.Equal(BookingStatus.Cancelled, booking.Status);
        }
        else
        {
            var ex = Assert.Throws<InvalidOperationException>(() =>
                booking.CancelAsSlotOwner(owner, owner, now, classStart, TimeSpan.FromHours(windowHours), "x"));
            Assert.Equal("booking.cancellation_window_expired", ex.Message);
        }
    }

    // D52-X17a (#11261, layer 2) — «Зарахувати» gives back ONLY a booking the failed payment's lapse cancelled; a future class needs a free seat, a class that has begun does not.
    private static BookingAggregate ConfirmedBooking()
    {
        var booking = BookingAggregate.Create(TenantId.New(), ClientId.New(), SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart.AddDays(10), nowUtc: FixedNow);
        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, FixedNow);
        return booking;
    }

    [Fact]
    public void ReinstateAfterLateSettlement_GivesBackABookingThePaymentLapseCancelled()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(FixedNow, FixedSlotStart.AddDays(10), TimeSpan.FromHours(2), "payment_failed");
        booking.ClearDomainEvents();

        booking.ReinstateAfterLateSettlement(remainingCapacity: 1, classHasBegun: false, FixedNow.AddMinutes(5));

        Assert.Equal(BookingStatus.Confirmed, booking.Status);
        Assert.Null(booking.CancelledAtUtc);
        Assert.Null(booking.CancellationReasonCode);
        Assert.Single(booking.DomainEvents.OfType<BookingConfirmed>());
    }

    [Fact]
    public void ReinstateAfterLateSettlement_NeedsAFreeSeat_ForAClassThatHasNotBegun_ButNotForOneThatHas()
    {
        var booking = ConfirmedBooking();
        booking.Cancel(FixedNow, FixedSlotStart.AddDays(10), TimeSpan.FromHours(2), "payment_failed");

        var ex = Assert.Throws<InvalidOperationException>(() => booking.ReinstateAfterLateSettlement(remainingCapacity: 0, classHasBegun: false, FixedNow));
        Assert.Equal("booking.class_is_full", ex.Message);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);

        booking.ReinstateAfterLateSettlement(remainingCapacity: 0, classHasBegun: true, FixedNow);
        Assert.Equal(BookingStatus.Confirmed, booking.Status);
    }

    [Theory]
    [InlineData("client_request")]
    [InlineData("class_cancelled")]
    [InlineData("host_transfer")]
    public void ReinstateAfterLateSettlement_RefusesABookingSomeoneElseCancelled(string reason)
    {
        var booking = ConfirmedBooking();
        booking.Cancel(FixedNow, FixedSlotStart.AddDays(10), TimeSpan.FromHours(2), reason);

        var ex = Assert.Throws<InvalidOperationException>(() => booking.ReinstateAfterLateSettlement(remainingCapacity: 5, classHasBegun: false, FixedNow));

        Assert.Equal("booking.not_cancelled_by_failed_payment", ex.Message);
        Assert.Equal(BookingStatus.Cancelled, booking.Status);
    }

    [Fact]
    public void ReinstateAfterLateSettlement_OnALiveBooking_IsSilent()
    {
        var booking = ConfirmedBooking();
        booking.ClearDomainEvents();

        booking.ReinstateAfterLateSettlement(remainingCapacity: 0, classHasBegun: false, FixedNow);

        Assert.Empty(booking.DomainEvents);
    }
}
