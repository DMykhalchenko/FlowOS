using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Domain;

public sealed class WaitlistEntryTests
{
    private static (TenantId, ClientId, SlotId) Ids() =>
        (TenantId.New(), ClientId.New(), SlotId.New());

    [Fact]
    public void Join_WhenSlotHasCapacity_ThrowsSlotNotAtCapacity()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: false, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));

        Assert.Equal("booking.slot_not_at_capacity", ex.Message);
    }

    [Fact]
    public void Join_WhenDuplicateEntry_ThrowsDuplicateWaitlistEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: true, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));

        Assert.Equal("booking.duplicate_waitlist_entry", ex.Message);
    }

    [Fact]
    public void Join_WhenBookerHoldsAnActiveBookingForTheSlot_ThrowsDuplicateActiveBooking()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero), bookerHasActiveBooking: true));

        Assert.Equal("booking.duplicate_active_booking", ex.Message);
    }

    // #6767 — an individual session has one seat and the practitioner chooses who takes it: no queue.
    [Fact]
    public void Join_OnAnIndividualSlot_IsRefused_EvenWhenTheSeatIsTaken()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, slotIsIndividual: true));

        Assert.Equal("booking.waitlist_not_offered_for_individual", ex.Message);
    }

    // The individual refusal must outrank «not at capacity»: otherwise an individual slot with a free seat
    // would answer "just book it" to a queue request, which is true but is not why the queue is refused.
    [Fact]
    public void Join_OnAnIndividualSlot_NamesTheIndividualRule_NotTheCapacityOne()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: false, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, slotIsIndividual: true));

        Assert.Equal("booking.waitlist_not_offered_for_individual", ex.Message);
    }

    [Fact]
    public void Join_Valid_CreatesQueuedEntryWithEvent()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 3, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Equal(3, entry.Position);
        var ev = entry.DomainEvents.OfType<WaitlistEntryCreated>().SingleOrDefault();
        Assert.NotNull(ev);
        Assert.Equal(tenantId, ev!.TenantId);
        Assert.Equal(3, ev.Position);
    }

    // #3745 — the tenant's booking-acceptance gate applies to the waitlist too: joining a queue is a
    // commitment the studio is not ready to make before the gate opens.
    [Fact]
    public void Join_WhenTenantBookingClosed_ThrowsBookingNotOpen()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, tenantBookingClosed: true));

        Assert.Equal("tenant.booking_not_open", ex.Message);
    }

    // Control: a caller that never resolves the gate (every pre-#3745 call site, e.g. host-side queue
    // management) must keep joining exactly as before.
    [Fact]
    public void Join_WhenTenantBookingClosedOmitted_CreatesQueuedEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
    }

    // #4787 — reverses #3665's "registration is deliberately NOT gated on confirmation": joining a
    // waitlist is gated exactly like booking a seat directly. Mirrors the tenantBookingClosed test above.
    [Fact]
    public void Join_WhenBookerEmailNotConfirmed_ThrowsEmailNotConfirmed()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, bookerEmailNotConfirmed: true));

        Assert.Equal("booking.email_not_confirmed", ex.Message);
    }

    // #5317 — a verified phone satisfies the email gate here exactly as it does in Booking.Create.
    // Queueing for a seat is the same act as taking one, so if these two disagreed the waitlist would be
    // a way around whichever gate was stricter.
    [Fact]
    public void Join_WhenBookerEmailNotConfirmedButPhoneVerified_Joins()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: true);

        Assert.Equal(1, entry.Position);
    }

    // #5317 control — with neither channel proven the refusal must stand, or the test above proves nothing.
    [Fact]
    public void Join_WhenBookerEmailNotConfirmedAndNoVerifiedPhone_StillThrowsEmailNotConfirmed()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, bookerEmailNotConfirmed: true, bookerHasVerifiedPhone: false));

        Assert.Equal("booking.email_not_confirmed", ex.Message);
    }

    // #4788 — the phone gate, mirroring the email one directly above.
    [Fact]
    public void Join_WhenBookerPhoneNotConfirmed_ThrowsPhoneNotConfirmed()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false, bookerPhoneNotConfirmed: true));

        Assert.Equal("booking.phone_not_confirmed", ex.Message);
    }

    // Control — the phone gate ships off, so the omitted case is what every caller does today.
    [Fact]
    public void Join_WhenBookerPhoneNotConfirmedOmitted_CreatesQueuedEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
    }

    // #6379 — the class's own instructor cannot queue for it either, mirroring Booking.Create's #3006
    // guard one aggregate over. Until this test, `Join` took no such fact at all: an instructor who
    // reached this method directly — the raw HTTP endpoint, or a facet-resolution race — could queue for
    // (and be promoted into) their own full class with no domain-level refusal whatsoever.
    [Fact]
    public void Join_WhenBookerIsSlotInstructor_ThrowsInstructorCannotBookOwnClass()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: true, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));

        Assert.Equal("booking.instructor_cannot_book_own_class", ex.Message);
    }

    // A refusal that also turns away everyone else is a worse defect than the one being fixed, and it
    // would pass a suite that only ever asserts the refusal — mirrors BookingTests' identical control.
    [Fact]
    public void Join_WhenBookerIsNotSlotInstructor_CreatesQueuedEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
    }

    // Control: a caller that never resolves the fact must keep joining exactly as before.
    [Fact]
    public void Join_WhenBookerEmailNotConfirmedOmitted_CreatesQueuedEntry()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
    }

    [Fact]
    public void TryPromote_WhenMembershipValid_PromotesAndEmitsEvent()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        var promoted = entry.TryPromote(membershipValid: true, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.True(promoted);
        Assert.Equal(WaitlistStatus.Promoted, entry.Status);
        Assert.NotNull(entry.PromotedAtUtc);
        Assert.NotNull(entry.DomainEvents.OfType<WaitlistPromoted>().SingleOrDefault());
    }

    // A promotion must say WHICH freed seat it answered (#2575) — it is the key a unique index uses to
    // refuse a second promotion for the same cancellation. Without it a redelivered BookingCancelled
    // promoted the next person in line, for a seat that was already offered to someone else.
    [Fact]
    public void TryPromote_RecordsTheCancellationItAnswered()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        var freedSeat = BookingId.New();

        entry.TryPromote(membershipValid: true, freedSeat, new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(freedSeat, entry.PromotedForBookingId);
    }

    [Fact]
    public void TryPromote_WhenMembershipInvalid_AnswersNoSeat()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        entry.TryPromote(membershipValid: false, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        // The seat was NOT answered — it must remain free for the next entry in the queue, and the key
        // must stay unclaimed so the unique index does not refuse that promotion.
        Assert.Null(entry.PromotedForBookingId);
    }

    [Fact]
    public void TryPromote_WhenMembershipInvalid_ReturnsFalseAndDoesNotChangeState()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        var promoted = entry.TryPromote(membershipValid: false, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.False(promoted);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Null(entry.PromotedAtUtc);
    }

    [Fact]
    public void TryPromote_WhenAlreadyPromoted_ThrowsInvalidWaitlistTransition()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var ex = Assert.Throws<InvalidOperationException>(() => entry.TryPromote(membershipValid: true, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    [Fact]
    public void Remove_WhenQueued_SetsRemovedStatus()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);

        entry.Remove("client_requested", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(WaitlistStatus.Removed, entry.Status);
        Assert.Equal("client_requested", entry.RemovalReasonCode);
        Assert.NotNull(entry.RemovedAtUtc);
    }

    // DEC-377 / #8294 — leaving the queue was the one silent way out of it.
    [Fact]
    public void Remove_WhenQueued_RaisesWaitlistEntryRemovedOnce_AndAFailedRemoveRaisesNothing()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        entry.ClearDomainEvents();

        entry.Remove("client_requested", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var removed = Assert.IsType<WaitlistEntryRemoved>(Assert.Single(entry.DomainEvents));
        Assert.Equal((tenantId, entry.Id, clientId, slotId, "client_requested"), (removed.TenantId, removed.EntryId, removed.ClientId, removed.SlotId, removed.ReasonCode));

        entry.ClearDomainEvents();
        Assert.Throws<InvalidOperationException>(() => entry.Remove("again", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));
        Assert.Empty(entry.DomainEvents);
    }

    [Fact]
    public void Remove_WhenAlreadyPromoted_ThrowsInvalidWaitlistTransition()
    {
        var (tenantId, clientId, slotId) = Ids();
        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false);
        entry.TryPromote(membershipValid: true, BookingId.New(), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero).AddDays(1), new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero));

        var ex = Assert.Throws<InvalidOperationException>(() => entry.Remove("too_late", new DateTimeOffset(2026, 1, 12, 9, 0, 0, TimeSpan.Zero)));

        Assert.Equal("booking.invalid_waitlist_transition", ex.Message);
    }

    // ── #3067 — the queue for a class that has begun ─────────────────────
    //
    // This is the likelier half of the defect, not the afterthought: a class that already happened is very
    // often FULL, and EventDetail routes a full class to «Стати в чергу» instead of the book key. So the
    // past-class path landed here by default. Queueing for a class that has begun is nonsense one step
    // removed — the queue exists to fill a seat someone vacates, and nobody vacates a seat in a class
    // that is over.

    [Fact]
    public void Join_WhenClassAlreadyStarted_ThrowsClassAlreadyStarted()
    {
        var (tenantId, clientId, slotId) = Ids();
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId,
                bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1,
                slotStartUtc: now.AddHours(-1), nowUtc: now, bookerHasActiveBooking: false));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    [Fact]
    public void Join_AtTheExactStartInstant_IsRefused()
    {
        var (tenantId, clientId, slotId) = Ids();
        var start = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId,
                bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1,
                slotStartUtc: start, nowUtc: start, bookerHasActiveBooking: false));

        Assert.Equal("booking.class_already_started", ex.Message);
    }

    // The guard must not turn away the queue it exists to protect.
    [Fact]
    public void Join_BeforeTheClassStarts_StillQueues()
    {
        var (tenantId, clientId, slotId) = Ids();
        var start = DateTimeOffset.UtcNow;

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId,
            bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1,
            slotStartUtc: start, nowUtc: start.AddSeconds(-1), bookerHasActiveBooking: false);

        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Single(entry.DomainEvents.OfType<WaitlistEntryCreated>());
    }

    // The capacity and duplicate guards run BEFORE the time guard, so a past class that is not full still
    // answers "not at capacity". Pinned because the ordering is load-bearing for the caller: EventDetail
    // only reaches Join when the class is full, and a reordering here would change which error it shows.
    [Fact]
    public void Join_PastClassThatIsNotFull_StillReportsNotAtCapacity()
    {
        var (tenantId, clientId, slotId) = Ids();
        var now = DateTimeOffset.UtcNow;

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId,
                bookerIsSlotInstructor: false, slotAtCapacity: false, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1,
                slotStartUtc: now.AddHours(-1), nowUtc: now, bookerHasActiveBooking: false));

        Assert.Equal("booking.slot_not_at_capacity", ex.Message);
    }

    // #4350 — mirrors Booking.Create's #4343 test pair: the STATUS half of IsBookableAt, one aggregate
    // over. EventDetail's waitlist path asked nothing, so a Cancelled or Draft slot's waitlist accepted
    // entries silently.
    [Fact]
    public void Join_WhenSlotStatusIsNotBookingOpen_ThrowsSlotNotOpenForBooking()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId,
                bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: false, nextPosition: 1,
                slotStartUtc: DateTimeOffset.UtcNow.AddHours(1), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }

    // Proves the status check is independent of the time check — refused regardless of how far away the
    // class is, same as Booking.Create's equivalent control test.
    [Fact]
    public void Join_WhenSlotStatusIsNotBookingOpen_RefusesRegardlessOfHowFarAwayTheClassIs()
    {
        var (tenantId, clientId, slotId) = Ids();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            WaitlistEntry.Join(tenantId, clientId, slotId,
                bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: false, nextPosition: 1,
                slotStartUtc: DateTimeOffset.UtcNow.AddDays(30), nowUtc: DateTimeOffset.UtcNow, bookerHasActiveBooking: false));

        Assert.Equal("booking.slot_not_open_for_booking", ex.Message);
    }
    private static WaitlistEntry JoinAsActor(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actor, TenantId tenantId, DateTimeOffset now) =>
        WaitlistEntry.Join(
            tenantId, BookingSubject.OfActor(actor), SlotId.New(), bookerIsSlotInstructor: false, slotAtCapacity: true,
            duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 3, slotStartUtc: now.AddDays(1), nowUtc: now,
            bookerHasActiveBooking: false);

    // DEC-282 (#8781) — an actor waits for a practitioner's class in a hall; the entry is the hall's tenant's and names no client.
    [Fact]
    public void Join_AsAnActor_RecordsTheActorAsTheSubject_AndHasNoClient()
    {
        var actor = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var tenantId = TenantId.New();

        var entry = JoinAsActor(actor, tenantId, new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero));

        Assert.Equal(BookingSubjectKind.PlatformActor, entry.SubjectKind);
        Assert.Equal(actor.Value, entry.SubjectId);
        Assert.Equal(tenantId, entry.TenantId);
        Assert.Equal(3, entry.Position);
        Assert.Equal(WaitlistStatus.Queued, entry.Status);
        Assert.Equal("booking.client_id_not_applicable_for_platform_subject",
            Assert.Throws<InvalidOperationException>(() => entry.ClientId).Message);
    }

    [Fact]
    public void Join_AsAClient_StaysAClientSubject()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero), bookerHasActiveBooking: false);

        Assert.Equal(BookingSubjectKind.Client, entry.SubjectKind);
        Assert.Equal(clientId, entry.ClientId);
        Assert.Equal(BookingSubject.OfClient(clientId), entry.Subject);
    }

    // The entry's events say whose they are, so a consumer never resolves an actor's id through the CRM: every event of the entry's life carries the kind.
    [Fact]
    public void AnActorsEntry_EveryEventCarriesTheActorKind()
    {
        var actor = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var now = new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var entry = JoinAsActor(actor, TenantId.New(), now);

        Assert.True(entry.TryPromote(true, BookingId.New(), now.AddDays(1), now.AddHours(1)));
        entry.ExpirePromotion(now.AddDays(1));
        entry.TryPromote(true, BookingId.New(), now.AddDays(2), now.AddHours(2));
        entry.AcceptPromotion(now.AddHours(2));

        var created = Assert.Single(entry.DomainEvents.OfType<WaitlistEntryCreated>());
        Assert.Equal(BookingSubjectKind.PlatformActor, created.SubjectKind);
        Assert.Equal(actor.Value, created.ClientId.Value);
        Assert.All(entry.DomainEvents.OfType<WaitlistPromoted>(), e => Assert.Equal(BookingSubjectKind.PlatformActor, e.SubjectKind));
        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionExpired>()).SubjectKind);
        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(entry.DomainEvents.OfType<WaitlistPromotionAccepted>()).SubjectKind);
    }

    [Fact]
    public void AnActorsEntry_Decline_AndLeave_CarryTheActorKind()
    {
        var actor = FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId.New();
        var now = new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero);
        var declined = JoinAsActor(actor, TenantId.New(), now);
        declined.TryPromote(true, BookingId.New(), now.AddDays(1), now.AddHours(1));
        declined.DeclinePromotion(now.AddHours(2));
        var left = JoinAsActor(actor, TenantId.New(), now);
        left.Remove("left", now.AddHours(1));

        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(declined.DomainEvents.OfType<WaitlistPromotionDeclined>()).SubjectKind);
        Assert.Equal(BookingSubjectKind.PlatformActor, Assert.Single(left.DomainEvents.OfType<WaitlistEntryRemoved>()).SubjectKind);
    }

    // An event of a client written before the kind existed has no kind at all, and must read as a client's: the default is the old meaning.
    [Fact]
    public void AClientsEvent_DefaultsToTheClientKind()
    {
        var (tenantId, clientId, slotId) = Ids();

        var entry = WaitlistEntry.Join(tenantId, clientId, slotId, bookerIsSlotInstructor: false, slotAtCapacity: true, duplicateWaitlistEntry: false, slotStatusIsBookingOpen: true, nextPosition: 1, slotStartUtc: new DateTimeOffset(2099, 1, 2, 9, 0, 0, TimeSpan.Zero), nowUtc: new DateTimeOffset(2099, 1, 1, 9, 0, 0, TimeSpan.Zero), bookerHasActiveBooking: false);

        Assert.Equal(BookingSubjectKind.Client, Assert.Single(entry.DomainEvents.OfType<WaitlistEntryCreated>()).SubjectKind);
    }
}
