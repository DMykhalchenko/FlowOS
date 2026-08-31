// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Booking.Domain.Entities;

public sealed class Booking : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public BookingId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public ClientId ClientId { get; private set; }
    public SlotId SlotId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public string? CancellationReasonCode { get; private set; }

    // First-touch UTM/referrer attribution captured client-side on the booking visitor's first
    // landing, threaded through to the moment of conversion (docs/architecture/
    // seo-analytics-attribution.md). Null when the visitor arrived with no campaign context.
    public AttributionInfo? Attribution { get; private set; }

    // #3106 — the membership this booking was made against, or null for pay-per-class.
    //
    // A RECORDED FACT, not a decision: the composition resolves which membership applies (owner ruling
    // 2026-07-20 — the one expiring soonest) and the booking remembers WHICH, so the answer to "what was
    // I let in on" survives. Until now it did not: the id reached the command, was handed to the
    // validation gate, and was then dropped (#3096).
    //
    // Two things depend on this being stored rather than re-derived. A client asking which membership
    // their visit came from has no other source — `RemainingVisits` has already moved by then. And visit
    // consumption (#3104) must spend from the SAME membership the person was admitted on; re-resolving at
    // attendance time is a second choice, made another day against different data, and could quietly take
    // the visit from a different membership while every test still reported "a visit was consumed".
    //
    // Null is a first-class answer meaning pay-per-class. It must never come to mean "we forgot to record
    // it" — that ambiguity is exactly what let `MembershipId` sit unused and unnoticed for so long, and in
    // a column it would be unfixable after the fact.
    public Guid? MembershipId { get; private set; }

    // #3249 — this booking was claimed as a trial (Feature A #3238 free, Feature B #3643 discounted). A
    // RECORDED FACT, mirroring MembershipId: the eligibility decision is made once, here, and the booking
    // remembers the outcome so "was this a trial?" survives without re-deriving it from booking history
    // that has since moved on. Default false; a booking is only a trial when a caller explicitly requests
    // one and it passes the eligibility guard below.
    public bool IsTrial { get; private set; }

    // #3643 — which BILLING mode this trial claim was made under. Meaningful only when IsTrial is true;
    // false for both "not a trial" and "a Free-mode trial" — the two are already told apart by IsTrial
    // itself, so this field only needs to add the one further distinction billing cares about. Deliberately
    // NOT the raw price: Booking must not reach Payments, and the price is Payments' state to change without
    // this aggregate's involvement (a studio may reprice its trial after this booking was claimed).
    public bool IsDiscountedTrial { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private Booking() { }

    private Booking(BookingId id, TenantId tenantId, ClientId clientId, SlotId slotId, DateTimeOffset requestedAtUtc, AttributionInfo? attribution, Guid? membershipId)
    {
        Id = id;
        TenantId = tenantId;
        ClientId = clientId;
        SlotId = slotId;
        RequestedAtUtc = requestedAtUtc;
        Status = BookingStatus.Requested;
        Attribution = attribution;
        MembershipId = membershipId;
    }

    // #3006 — `bookerIsSlotInstructor` is REQUIRED, positionally, with no default. The teacher of a class
    // cannot also take a seat in it, and until now the rule could not even be stated here: the aggregate
    // never learns the slot's instructor, because Booking must not reference Scheduling. So the caller
    // resolves it (actor → StudioInstructor.LinkedActorId, DEC-032) and the domain decides.
    //
    // No default value, for the same reason ScheduleSlot.Create takes `discipline` positionally: a default
    // makes every existing caller compile unchanged and silently opt out, which is precisely how this hole
    // survived #2719 — that fix removed the teacher's «Записатися» button and left seven other entry
    // points reaching the same unguarded handler. Required, the compiler names all of them.
    // #3067 — `slotStartUtc`/`nowUtc` are REQUIRED and positional, for exactly the reason stated above, and
    // this hole is the proof that the reason is real. `ScheduleSlot.IsBookableAt` (#2805) already carries
    // this rule and its comment claims "every booking entry point asks it" — but it is a PREDICATE a caller
    // must remember to invoke, not an invariant, and today 3 of 7 entry points invoke it. The in-app
    // EventDetail path invokes nothing, so a booking on a class that already happened was created AND
    // confirmed. A rule that lives in a predicate is a rule each caller may quietly skip; the same shape as
    // #2719 above, one layer along.
    //
    // The times are passed rather than resolved here because Booking must not reference Scheduling — the
    // same constraint that makes `Cancel` take `classStartUtc`. The domain decides; the caller only reports.
    // #3249 — `trialRequested`/`hasPriorConfirmedBookingInDiscipline` are trailing and default false, and
    // that default is SAFE, unlike the required-positional guards above (#3006/#3067): a caller that omits
    // them books normally and is charged — no unguarded access is opened. The security concern (a free
    // trial is not charged) can only arise when a caller explicitly asks for one, and that path is gated
    // here. Booking cannot reach Payments or the booking history, so the caller reports the two raw facts
    // and the domain decides — the eligibility rule (owner ruling 2026-07-22: one trial per discipline,
    // any prior CONFIRMED booking in it disqualifies) is enforced here so no caller can bypass it. The
    // provider-enabled + priced-class preconditions are resolved before a trial is ever requested (A3/Web).
    // #3745 — `tenantBookingClosed` trails and defaults false, the same shape as trialRequested below:
    // only the public entry points (the storefront's own HTTP API, the Telegram bot) resolve the tenant's
    // booking-acceptance gate and pass the real fact; an admin/host/seed caller that never computes it
    // books exactly as before.
    // #3643 — `trialIsDiscounted` is trailing/defaulted for the same reason: a caller that omits it books a
    // Free-mode trial (today's only behaviour), so no existing caller's meaning silently changes.
    // #4343 — `slotStatusIsBookingOpen` is REQUIRED, no default, for exactly the #3067 reason above: it is
    // the STATUS half of `ScheduleSlot.IsBookableAt` (Status == BookingOpen && start > now), and #3067 only
    // moved the TIME half into this aggregate. The status half stayed a predicate 3 of 7 callers asked —
    // the in-app EventDetail path asked nothing, so a booking was created AND confirmed on a class that was
    // Cancelled or still a Draft. A default here would let every caller that has not been updated for this
    // change compile unchanged and silently opt out, which is the exact hole this parameter closes.
    // #4787 — `bookerEmailNotConfirmed` is trailing/defaulted false, the same shape as `tenantBookingClosed`
    // (#3745): Booking cannot reference Platform/Auth, so only a caller that resolves the acting user's
    // FlowOSUser.EmailConfirmed itself can report the real fact — the self-service entry points
    // (PublicBookingEndpoints' storefront POST, EventDetailClient.RegisterAsync). Admin/host-created and
    // Telegram-bot bookings act on behalf of a client rather than the signed-in person's own account and are
    // unaffected, exactly like tenantBookingClosed's own default.
    public static Booking Create(TenantId tenantId, ClientId clientId, SlotId slotId, bool tenantSuspended, bool bookerIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, AttributionInfo? attribution = null, Guid? membershipId = null, bool trialRequested = false, bool hasPriorConfirmedBookingInDiscipline = false, bool tenantBookingClosed = false, bool trialIsDiscounted = false, bool bookerEmailNotConfirmed = false, bool bookerPhoneNotConfirmed = false)
    {
        if (tenantSuspended)
        {
            throw new InvalidOperationException("tenant.suspended");
        }

        if (tenantBookingClosed)
        {
            throw new InvalidOperationException("tenant.booking_not_open");
        }

        // #4787 — reverses #3665's "registration is deliberately NOT gated on confirmation": account
        // CREATION is still ungated, but booking/enrolling now is. Checked before the instructor/status/time
        // guards below for no particular ordering reason other than matching tenantBookingClosed's position.
        if (bookerEmailNotConfirmed)
        {
            throw new InvalidOperationException("booking.email_not_confirmed");
        }

        // #4788 — the same shape as the email gate one line up, and deliberately a SEPARATE flag rather
        // than one "contactNotVerified": the two are refused for different reasons and the caller must
        // be able to tell the person WHICH one to go and fix.
        //
        // Unlike email, the caller passes `true` here only when the host has switched the phone gate on
        // (Registration:RequireVerifiedPhoneForBooking). Verifying a phone is free only through a
        // STUDIO's Telegram bot — every bot and binding in this product is tenant-owned — so a studio
        // that has not configured one offers its clients no way to satisfy this rule. Shipping it
        // enforced by default would lock those people out of booking with no door to walk through.
        if (bookerPhoneNotConfirmed)
        {
            throw new InvalidOperationException("booking.phone_not_confirmed");
        }

        if (bookerIsSlotInstructor)
        {
            throw new InvalidOperationException("booking.instructor_cannot_book_own_class");
        }

        // #4343 — the STATUS half of IsBookableAt, enforced here as an invariant rather than left to a
        // predicate a caller may forget to ask (see the comment above).
        if (!slotStatusIsBookingOpen)
        {
            throw new InvalidOperationException("booking.slot_not_open_for_booking");
        }

        // A class that has begun cannot be joined. `>=` and not `>`: booking at the exact start instant is
        // joining something already under way, and an inclusive bound also leaves no tick in which a race
        // could slip a booking through.
        if (nowUtc >= slotStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        if (trialRequested && hasPriorConfirmedBookingInDiscipline)
        {
            throw new InvalidOperationException("trial.not_eligible_for_discipline");
        }

        // A caller cannot mark a non-trial booking discounted — defensive, mirrors the shape of the guard
        // above: this aggregate is the one place that can refuse it, since the two facts arrive as two
        // independent booleans from a caller that composed them (Web).
        if (trialIsDiscounted && !trialRequested)
        {
            throw new InvalidOperationException("trial.discounted_flag_without_trial");
        }

        var booking = new Booking(BookingId.New(), tenantId, clientId, slotId, nowUtc, attribution, membershipId);
        booking.AddEvent(new BookingCreated(tenantId, booking.Id, clientId, slotId, nowUtc));

        if (trialRequested)
        {
            booking.IsTrial = true;
            booking.IsDiscountedTrial = trialIsDiscounted;
            booking.AddEvent(new TrialClassClaimed(tenantId, booking.Id, clientId, slotId, nowUtc, trialIsDiscounted));
        }

        return booking;
    }

    public void Confirm(int remainingCapacity, bool duplicateActiveBooking)
    {
        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }

        if (duplicateActiveBooking)
        {
            throw new InvalidOperationException("booking.duplicate_active_booking");
        }

        if (remainingCapacity <= 0)
        {
            throw new InvalidOperationException("booking.class_is_full");
        }

        Status = BookingStatus.Confirmed;
        ConfirmedAtUtc = DateTimeOffset.UtcNow;
        AddEvent(new BookingConfirmed(TenantId, Id, ClientId, SlotId, MembershipId, IsTrial, DateTimeOffset.UtcNow, IsDiscountedTrial));
    }

    public void Cancel(DateTimeOffset nowUtc, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        var cancellationDeadline = classStartUtc - cancellationWindow;
        if (nowUtc > cancellationDeadline)
        {
            throw new InvalidOperationException("booking.cancellation_window_expired");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = reasonCode;
        AddEvent(new BookingCancelled(TenantId, Id, ClientId, SlotId, nowUtc, reasonCode));
    }

    private void AddEvent(object @event)
    {
        _domainEvents.Add(@event);
    }
}
