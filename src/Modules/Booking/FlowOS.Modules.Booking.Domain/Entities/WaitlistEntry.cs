// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Booking.Domain.Entities;

public sealed class WaitlistEntry : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public WaitlistEntryId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    // DEC-282 (#8781) — who waits: a studio's CRM client, or — for a practitioner's class in a hall — the person's PlatformActor under the
    // hall's tenant, with no studio client. Stored as (kind, id) the way Booking stores its subject; `ClientId` is the backward-compatible view
    // every tenant-scoped consumer reads, and it throws for an actor entry rather than invent a client.
    public BookingSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }

    [JsonIgnore]
    public BookingSubject Subject => new(SubjectKind, SubjectId);

    [JsonIgnore]
    public ClientId ClientId => Subject.AsClientId();
    public SlotId SlotId { get; private set; }
    public WaitlistStatus Status { get; private set; }
    public int Position { get; private set; }
    public DateTimeOffset JoinedAtUtc { get; private set; }
    public DateTimeOffset? PromotedAtUtc { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }
    public string? RemovalReasonCode { get; private set; }

    // WHICH freed seat this promotion answered (#2575). A promotion is caused by exactly one
    // cancellation, and a cancellation frees exactly one seat — so this is the promotion's natural
    // key, and a UNIQUE INDEX on (TenantId, PromotedForBookingId) is what makes a redelivered
    // `BookingCancelled` promote nobody new.
    //
    // The guard cannot live in the capacity count, because a promotion deliberately takes no seat:
    // the seat is not held (owner ruling 2026-07-12) — whoever books first takes it. So on a replay
    // the slot still counts as having a free place, and without this key the reaction cheerfully
    // promotes the NEXT person in line, marking them Promoted for a seat already offered to someone
    // else and dropping them out of the queue forever.
    public BookingId? PromotedForBookingId { get; private set; }

    // WHEN the offer lapses (#2602, owner decision 2026-07-13: two hours, then back into the queue).
    //
    // A promotion does not HOLD the seat (owner ruling 2026-07-12 — whoever books first takes it), and until
    // now it also never ENDED. So a person who was offered a seat and never came back left it free and
    // offered to nobody: the cancellation that freed it had already been answered, and no event would ever
    // fire again. Person #2 waited for a seat that was physically empty and would never hear about it.
    public DateTimeOffset? PromotionExpiresAtUtc { get; private set; }

    // The window is FLOATING (#7676, D50-S2 / DEC-356 item 2, owner 2026-10-13): the seat is held up to two
    // hours — long enough to see a message and act on it, short enough that a class tomorrow morning is not
    // held hostage by someone who read it and shrugged — but never past thirty minutes before the start; and in
    // the last two hours before the class it is thirty minutes flat (a class in 90 minutes cannot wait two
    // hours for a reply). Read `WindowFor` for the whole rule.
    public static readonly TimeSpan PromotionWindow = TimeSpan.FromHours(2);

    public static readonly TimeSpan LastHoursThreshold = TimeSpan.FromHours(2);
    public static readonly TimeSpan LastHoursWindow = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan StartBuffer = TimeSpan.FromMinutes(30);

    /// <summary>How long an offer made at <paramref name="now"/> for a class starting at
    /// <paramref name="slotStartUtc"/> is held. Up to two hours, not past 30 minutes before the start; when the
    /// class is two hours away or less, 30 minutes — and never past the start itself.</summary>
    public static TimeSpan WindowFor(DateTimeOffset now, DateTimeOffset slotStartUtc)
    {
        var untilStart = slotStartUtc - now;
        if (untilStart <= TimeSpan.Zero)
            return TimeSpan.Zero;

        if (untilStart <= LastHoursThreshold)
            return untilStart < LastHoursWindow ? untilStart : LastHoursWindow;

        var beforeStartBuffer = untilStart - StartBuffer;
        return beforeStartBuffer < PromotionWindow ? beforeStartBuffer : PromotionWindow;
    }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private WaitlistEntry() { }

    private WaitlistEntry(
        WaitlistEntryId id, TenantId tenantId, BookingSubject subject,
        SlotId slotId, int position, DateTimeOffset joinedAtUtc)
    {
        Id = id;
        TenantId = tenantId;
        SubjectKind = subject.Kind;
        SubjectId = subject.Id;
        SlotId = slotId;
        Position = position;
        JoinedAtUtc = joinedAtUtc;
        Status = WaitlistStatus.Queued;
    }

    // #3067 — `slotStartUtc`/`nowUtc` are REQUIRED and positional, matching Booking.Create. The waitlist is
    // where this rule is EASIEST to forget and the surface most likely to hit it: a class that already
    // happened is very often full, and EventDetail routes a full class to «Стати в чергу» instead of the book
    // key — so the past-class defect lands here by default rather than by accident.
    //
    // Queueing for a class that has begun is nonsense one step removed: the queue exists to fill a seat
    // someone vacates, and nobody vacates a seat in a class that is over.
    // #3745 — `tenantBookingClosed` trails and defaults false, mirroring Booking.Create's own gate param:
    // only a caller that resolves the tenant's booking-acceptance gate (Platform.Tenant.IsBookingOpen —
    // WaitlistEntry cannot reference Platform) passes the real fact; a host/staff caller managing the
    // queue by hand keeps working unchanged.
    // #4350 — `slotStatusIsBookingOpen` is REQUIRED, no default, mirroring #4343's identical parameter on
    // Booking.Create: this is the same STATUS half of IsBookableAt, one aggregate over. A default would let
    // an unupdated caller compile unchanged and silently queue entries against a Cancelled or Draft slot —
    // the same hole #4343 closed for booking creation.
    // #6767 — `slotIsIndividual` trails and defaults false like tenantBookingClosed: the host resolves it from
    // Scheduling (Booking cannot reference it) via SlotStartLookup, so every production caller passes the real fact.
    // #6379 — `bookerIsSlotInstructor` is REQUIRED, positionally, with no default — the same shape #3006
    // gives Booking.Create's own copy of this fact, for the same reason: a default would let every existing
    // caller compile unchanged and silently opt out, which is exactly how a class's own instructor could
    // queue for (and be promoted into) their own full class with no domain-level refusal at all.
    public static WaitlistEntry Join(
        TenantId tenantId, ClientId clientId, SlotId slotId, bool bookerIsSlotInstructor,
        bool slotAtCapacity, bool duplicateWaitlistEntry, bool slotStatusIsBookingOpen, int nextPosition,
        DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, bool bookerHasActiveBooking, bool tenantBookingClosed = false,
        bool bookerPhoneNotConfirmed = false, bool slotIsIndividual = false)
    {
        // The delegate below asks again; this call is here because InstructorSelfParticipationGuardTests holds EVERY public slot-participation factory to
        // the guard itself — a guard that exempted «thin overloads» would be the hole the next overload falls through (#6379).
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

        return Join(
            tenantId, BookingSubject.OfClient(clientId), slotId, bookerIsSlotInstructor, slotAtCapacity, duplicateWaitlistEntry,
            slotStatusIsBookingOpen, nextPosition, slotStartUtc, nowUtc, bookerHasActiveBooking, tenantBookingClosed,
            bookerPhoneNotConfirmed, slotIsIndividual);
    }

    // DEC-282 (#8781) — the same guards for either subject. A PlatformActor joins a queue of the hall's tenant (DEC-276): the tenant is the
    // place's, the person is not its client.
    public static WaitlistEntry Join(
        TenantId tenantId, BookingSubject subject, SlotId slotId, bool bookerIsSlotInstructor,
        bool slotAtCapacity, bool duplicateWaitlistEntry, bool slotStatusIsBookingOpen, int nextPosition,
        DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, bool bookerHasActiveBooking, bool tenantBookingClosed = false,
        bool bookerPhoneNotConfirmed = false, bool slotIsIndividual = false)
    {
        if (tenantBookingClosed)
            throw new InvalidOperationException("tenant.booking_not_open");

        // #4788 — mirrors Booking.Create's phone gate: the caller only passes true when the gate is switched on.
        if (bookerPhoneNotConfirmed)
            throw new InvalidOperationException("booking.phone_not_confirmed");

        // #6379 — same guard, same error key, as Booking.Create's own instructor-self-check (#3006):
        // queueing for a seat is the same act as taking one, one aggregate over, so the class's own
        // instructor is refused here exactly as they already are there.
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

        // #6767 — an individual session has ONE seat and the practitioner decides who takes it, so a queue
        // for it has no meaning; refused before the capacity check because a booked individual slot is
        // always "at capacity" and would otherwise be the one place the queue was accepted.
        if (slotIsIndividual)
            throw new InvalidOperationException("booking.waitlist_not_offered_for_individual");

        // AUD-BOOK-002 / #8667 — INV-BKG-007. A client who already holds an active booking for the slot has
        // a seat; a queue place for the same slot can only end in the accept path's refusal with this key,
        // after another client was passed over. Same key as Booking.Confirm's duplicate check. Required, no
        // default (#3067): a caller that forgets the fact must not compile into «no booking»; JoinWaitlistHandler
        // is the only production caller and passes the real answer.
        if (bookerHasActiveBooking)
            throw new InvalidOperationException("booking.duplicate_active_booking");

        if (!slotAtCapacity)
            throw new InvalidOperationException("booking.slot_not_at_capacity");

        if (duplicateWaitlistEntry)
            throw new InvalidOperationException("booking.duplicate_waitlist_entry");

        // #4350 — the STATUS half of IsBookableAt, mirroring Booking.Create's #4343 guard.
        if (!slotStatusIsBookingOpen)
            throw new InvalidOperationException("booking.slot_not_open_for_booking");

        if (nowUtc >= slotStartUtc)
            throw new InvalidOperationException("booking.class_already_started");

        var entry = new WaitlistEntry(
            WaitlistEntryId.New(), tenantId, subject, slotId, nextPosition, nowUtc);
        entry._domainEvents.Add(new WaitlistEntryCreated(
            tenantId, entry.Id, new ClientId(subject.Id), slotId, nextPosition, nowUtc, subject.Kind));
        return entry;
    }

    // Returns false when the entry must be skipped (membership expired/frozen at promotion time).
    //
    // `promotedForBookingId` is the cancellation this promotion answers — see PromotedForBookingId.
    // `slotStartUtc` fixes the floating window (WindowFor); `nowUtc` is the instant of the promotion.
    public bool TryPromote(
        bool membershipValid, BookingId promotedForBookingId, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc)
    {
        if (Status != WaitlistStatus.Queued)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        if (!membershipValid)
            return false;

        // A class that has begun has no seat to offer; the application does not ask, and the domain refuses
        // rather than mint an offer that is already expired.
        if (slotStartUtc <= nowUtc)
            throw new InvalidOperationException("booking.class_already_started");

        Status = WaitlistStatus.Promoted;
        PromotedAtUtc = nowUtc;
        PromotionExpiresAtUtc = nowUtc + WindowFor(nowUtc, slotStartUtc);
        PromotedForBookingId = promotedForBookingId;
        _domainEvents.Add(new WaitlistPromoted(TenantId, Id, new ClientId(SubjectId), SlotId, nowUtc, PromotionExpiresAtUtc!.Value, SubjectKind));
        return true;
    }

    public bool IsPromotionExpired(DateTimeOffset now)
        => Status == WaitlistStatus.Promoted
        && PromotionExpiresAtUtc is { } expiry
        && now >= expiry;

    // The offer lapsed. The person goes BACK INTO THE QUEUE — they keep their position, because missing a
    // two-hour window is a missed message, not a forfeited relationship (owner, 2026-07-13).
    //
    // Returns the cancelled booking whose seat this promotion was answering, because the caller must now
    // offer that same seat to the next person — and RELEASING that key is the whole point of this method.
    // `PromotedForBookingId` is unique per tenant (#2575): it is what makes one freed seat answerable once.
    // Leaving it set on a lapsed promotion would make the seat answerable NEVER AGAIN — the very defect
    // #2602 is about, moved one layer down and made permanent.
    public BookingId ExpirePromotion(DateTimeOffset now)
    {
        if (Status != WaitlistStatus.Promoted)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        if (!IsPromotionExpired(now))
            throw new InvalidOperationException("booking.promotion_not_yet_expired");

        var seat = PromotedForBookingId!.Value;

        Status = WaitlistStatus.Queued;
        PromotedAtUtc = null;
        PromotionExpiresAtUtc = null;
        PromotedForBookingId = null;

        _domainEvents.Add(new WaitlistPromotionExpired(TenantId, Id, new ClientId(SubjectId), SlotId, seat, now, SubjectKind));
        return seat;
    }

    // #7322 — the promoted client takes the held seat. The entry leaves the queue for good (Accepted) and
    // KEEPS PromotedForBookingId: that seat is answered and now taken, so a redelivered cancellation must
    // still promote nobody (#2575). Accepting after the window ran out is refused even if the expiry job has
    // not caught up yet — the offer was already over.
    public void AcceptPromotion(DateTimeOffset now)
    {
        if (Status != WaitlistStatus.Promoted)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        if (IsPromotionExpired(now))
            throw new InvalidOperationException("booking.promotion_expired");

        Status = WaitlistStatus.Accepted;
        PromotionExpiresAtUtc = null;

        _domainEvents.Add(new WaitlistPromotionAccepted(TenantId, Id, new ClientId(SubjectId), SlotId, now, SubjectKind));
    }

    // #7322 — the promoted client refuses the seat. Decided: an explicit «no» is not a missed message, so the
    // entry is Removed (reason promotion_declined) rather than returned to the queue as ExpirePromotion does —
    // otherwise the next freed seat would be offered to someone who just said they do not want one. DEC-002's
    // FIFO still holds for everyone who stays. The seat is released exactly as on expiry and returned so the
    // caller offers it to the next person.
    public BookingId DeclinePromotion(DateTimeOffset now)
    {
        if (Status != WaitlistStatus.Promoted)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        var seat = PromotedForBookingId!.Value;

        Status = WaitlistStatus.Removed;
        RemovedAtUtc = now;
        RemovalReasonCode = "promotion_declined";
        PromotionExpiresAtUtc = null;
        PromotedForBookingId = null;

        _domainEvents.Add(new WaitlistPromotionDeclined(TenantId, Id, new ClientId(SubjectId), SlotId, seat, now, SubjectKind));
        return seat;
    }

    // #8668 / AUD-BOOK-003 — the class was cancelled, so the queue for it has nothing to wait for. Unlike Remove
    // (a person leaving), this closes a Queued entry AND withdraws a live offer: a Promoted entry would
    // otherwise lapse back into the queue and have its seat re-offered for a class that will never happen.
    // PromotedForBookingId is released as in DeclinePromotion — the seat it answered no longer exists.
    public void CloseBecauseClassCancelled(DateTimeOffset now)
    {
        if (Status is not (WaitlistStatus.Queued or WaitlistStatus.Promoted))
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        Status = WaitlistStatus.Removed;
        RemovedAtUtc = now;
        RemovalReasonCode = BookingCancellationReasons.ClassCancelled;
        PromotionExpiresAtUtc = null;
        PromotedForBookingId = null;

        _domainEvents.Add(new WaitlistEntryRemoved(TenantId, Id, new ClientId(SubjectId), SlotId, BookingCancellationReasons.ClassCancelled, now, SubjectKind));
    }

    // #12078 — the reason a queue place of a merged-away subject is closed instead of moved: the survivor already waits for, or holds, that class.
    public const string MergedDuplicateReason = "client_merged";

    // #12078 — a merge moves the retired subject's queue place, with its position and any live offer, onto the survivor, so a freed seat reaches the
    // person and not a tombstone. Any status moves (a closed entry is the survivor's history now). The kind never changes: a client merge moves
    // client places, an account merge actor places. A place that already points at the survivor is a no-op, so a redelivered merge changes nothing.
    public void MoveSubjectOnMerge(BookingSubject survivor, DateTimeOffset nowUtc)
    {
        if (survivor.Kind != SubjectKind)
            throw new InvalidOperationException("booking.waitlist_subject_kind_mismatch");

        if (survivor.Id == SubjectId)
            return;

        var retired = SubjectId;
        SubjectId = survivor.Id;
        _domainEvents.Add(new WaitlistEntrySubjectReassignedOnMerge(TenantId, Id, SubjectKind, survivor.Id, retired, nowUtc));
    }

    // #12111 — a merge found the survivor already holding the class this offer is for (a booking, or an offer of their own): one person takes one seat,
    // so this offer can only lapse while the seat sits held. It ends at once, closed for the merge (MergedDuplicateReason), and the seat is released
    // and returned exactly as in DeclinePromotion, so the caller offers it to the next person. WaitlistPromotionDeclined is raised on purpose: its
    // consumers are the ones an ended offer needs — the «take the seat» item of THIS subject closes, the person · class row is re-read.
    public BookingId WithdrawOfferOnMerge(DateTimeOffset now)
    {
        if (Status != WaitlistStatus.Promoted)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        var seat = PromotedForBookingId!.Value;

        Status = WaitlistStatus.Removed;
        RemovedAtUtc = now;
        RemovalReasonCode = MergedDuplicateReason;
        PromotionExpiresAtUtc = null;
        PromotedForBookingId = null;

        _domainEvents.Add(new WaitlistPromotionDeclined(TenantId, Id, new ClientId(SubjectId), SlotId, seat, now, SubjectKind));
        return seat;
    }

    public void Remove(string reasonCode, DateTimeOffset nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status != WaitlistStatus.Queued)
            throw new InvalidOperationException("booking.invalid_waitlist_transition");

        Status = WaitlistStatus.Removed;
        RemovedAtUtc = nowUtc;
        RemovalReasonCode = reasonCode;

        _domainEvents.Add(new WaitlistEntryRemoved(TenantId, Id, new ClientId(SubjectId), SlotId, reasonCode, nowUtc, SubjectKind));
    }
}
