// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Booking.Domain.Entities;

// DEC-119, amended by DEC-276 items 2–4 (#7480) — sheds ITenantOwned for INullableTenantOwned: a
// venue-less (DEC-107/hoteling) booking has no tenant at all. DEC-119 originally made Subject and
// TenantId ONE axis (Subject.Kind == PlatformActor iff TenantId is null); DEC-276 relaxes the "iff" to
// two implications, because a practitioner's slot may sit in a studio's LEASED hall and a booking of it
// must keep the tenant of the PLACE yet stay the student's PlatformActor (no studio CRM Client):
//   • TenantId is null  ⇒  Subject.Kind == PlatformActor   (equivalently: a Client subject always has a tenant)
//   • Subject.Kind == PlatformActor  MAY now carry a tenant, but ONLY for a slot a practitioner owns.
// The first implication holds for every booking and is guarded in the private constructor; the second
// (the owner-kind condition) is enforced by CreateForActorOnTenantSlot, which the aggregate cannot check
// itself — Booking must not reference Scheduling, so the caller states the owner kind. The four factories:
// Create()/CreateForWalkIn() mint a Client subject with a tenant; CreateForVenuelessEvent() and
// CreateForActorOnTenantSlot() mint an actor subject with, respectively, no tenant or the tenant of the place.
public sealed class Booking : INullableTenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    // Nullable, EF-mapped storage — present iff this is a tenant-scoped (Client-subject) booking.
    // DEC-119 addendum (docs/domain/decision-log.md): the public TenantId/ClientId properties below
    // stay non-nullable and throw only for a venue-less booking, precisely so the ~90 existing
    // consumers across Attendance/Memberships/Payments/CRM/Web need no change — none of them can
    // produce or reach a venue-less booking today (DEC-107 keeps those modules tenant-required).
    public TenantId? TenantIdOrNull { get; private set; }

    public BookingId Id { get; private set; }

    // Backward-compatible view for every existing tenant-scoped consumer. Throws only for a
    // venue-less booking, a state no caller before #5158 could construct. JsonIgnore: a throwing
    // getter must never be reachable from reflection-based serialization (nothing serializes Booking
    // directly today, but the sibling domain-event records DO get serialized by
    // DomainEventOutboxInterceptor, and that IS where this would otherwise crash an outbox write for
    // a real venue-less booking — kept here too for the same reason, defensively).
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("booking.tenant_id_not_applicable_for_platform_subject");

    TenantId? INullableTenantOwned.TenantId => TenantIdOrNull;

    // Stored as two plain scalars rather than BookingSubject directly (unlike ScheduleSlot.Owner,
    // which is a genuine EF ComplexProperty): EF Core's HasIndex has no supported way to index into a
    // ComplexProperty's sub-member in the version this project is on (measured while writing this
    // migration — both the lambda and the dotted-string HasIndex overloads reject it), and the
    // duplicate-booking guard below needs an index on exactly that sub-member. Subject itself stays
    // the canonical, EF-invisible view every other piece of code reads.
    public BookingSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }

    [JsonIgnore]
    public BookingSubject Subject => new(SubjectKind, SubjectId);

    // Backward-compatible view for every existing tenant-scoped consumer. Throws only for a
    // venue-less booking, a state no caller before #5158 could construct.
    [JsonIgnore]
    public ClientId ClientId => Subject.AsClientId();

    public SlotId SlotId { get; private set; }
    public BookingStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? ConfirmedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }
    public string? CancellationReasonCode { get; private set; }

    // DEC-405 (#10302) — the outcome the person cancelling the class chose for this booking's payment. Null =
    // no choice, which means a refund (D50-S2). Set while the booking is live, read when the class is cancelled.
    public ClassCancelOutcome? ClassCancelOutcome { get; private set; }

    // #7368 — when this participant first joined the online class THROUGH FlowOS (the dock key ran the
    // join command). Null until then; set once and never cleared, so it is also the per-(participant, slot)
    // idempotency guard that makes a second tap and an outbox redelivery of OnlineJoined no-ops.
    public DateTimeOffset? OnlineJoinedAtUtc { get; private set; }

    // #11577 layer 3 (D52-X43a) — the teacher whose class has NO studio marks «оплачено» herself when she is paid on the spot. A class with no studio has no order, so this is a fact on the booking, not a
    // payment: nothing is charged, refunded or settled by it. Null: not marked; no backfill — no existing booking had the mark.
    public DateTimeOffset? PaidOnSiteAtUtc { get; private set; }

    // #8370 — the person took the seat and chose to settle at the studio instead of paying online: a fact about the choice, not about the money, so the owner's roster can say «на місці» beside «не оплачено».
    // False for every row that predates the column and for a seat paid online or drawn from a membership.
    public bool PayAtStudioChosen { get; private set; }

    // #7328 — how the booking came to exist; SelfService (0) for every row that predates the column.
    public BookingSource Source { get; private set; }

    public BookingAuthor Author { get; private set; }

    // #7635 (DEC-341) — the door a self-made booking came through (the public page or the app); null where no door is claimed.
    public BookedThrough? BookedThrough { get; private set; }

    // #11965 — the booking this one replaced when a person moved to another class (a reschedule or a host transfer). The move keeps the
    // original's attribution and door, so a first-touch count must not take the replacement for a second arrival; null for every other booking.
    public Guid? RescheduledFromBookingId { get; private set; }

    // D52-X70 (#12332) — the person moved here THEMSELVES after the free-cancellation deadline of the class they left (or of one before it in the same chain of own moves), so
    // the move opened no new deadline. False for a host's move, an accepted proposal and every booking made before the column.
    public bool MovedAfterCancellationDeadline { get; private set; }

    // #7370 / DEC-233 — how the person attends: InPerson (0) for every row that predates the column. An in-person-only
    // class fixes InPerson and an online-only class fixes Online; only a hybrid class asks. Seats of the hall are counted
    // over InPerson bookings only (see Confirm).
    public AttendanceMode AttendanceMode { get; private set; }

    // First-touch UTM/referrer attribution captured client-side on the booking visitor's first
    // landing, threaded through to the moment of conversion (docs/architecture/
    // seo-analytics-attribution.md). Null when the visitor arrived with no campaign context.
    public AttributionInfo? Attribution { get; private set; }

    // #12748 — the last non-direct touch before this booking, beside the first one above; the channel counts keep reading the first.
    // Null for a direct visitor and for the replacement a move creates (the counts skip it and read the original).
    public AttributionInfo? LastTouch { get; private set; }

    // Recorded once, at creation, like the consent below.
    public void RecordLastTouch(AttributionInfo? lastTouch)
    {
        if (LastTouch is not null)
            throw new InvalidOperationException("booking.last_touch_already_recorded");

        LastTouch = lastTouch;
    }

    // DEC-281 — the platform terms and policy this booking was made under; null for a booking made at a door that records none (a staff booking, a Telegram booking).
    public ConsentRecord? Consent { get; private set; }

    // Recorded once, at creation: a later call would rewrite what the person agreed to.
    public void RecordConsent(ConsentRecord consent)
    {
        if (Consent is not null)
            throw new InvalidOperationException("booking.consent_already_recorded");

        Consent = consent;
    }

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

    // #12666 — the abonement a TEACHER sold this student (Memberships' TeacherMembership, DEC-417), recorded when the student books that teacher's own
    // class. Kept apart from MembershipId on purpose: every reader of MembershipId means a studio membership (the studio visit draw, the studio late-cancel
    // charge, the roster's «за абонементом»), and a teacher's abonement read there would be drawn or charged as the studio's. Recorded, never re-resolved,
    // for the same reason as MembershipId above: the seal draws from the abonement the student was admitted on. Null means pay-per-class.
    public Guid? TeacherMembershipId { get; private set; }

    // #3249 — this booking was claimed as a trial (Feature A #3238 free, Feature B #3643 discounted). A
    // RECORDED FACT, mirroring MembershipId: the eligibility decision is made once, here, and the booking
    // remembers the outcome so "was this a trial?" survives without re-deriving it from booking history
    // that has since moved on. Default false; a booking is only a trial when a caller explicitly requests
    // one and it passes the eligibility guard below.
    public bool IsTrial { get; private set; }

    public const int MaxStudentNoteLength = 500;

    // #9046 layer 3 — the SHA-256 (lowercase hex) of the booking's personal link token, for a guest who has no
    // account to prove the booking is theirs. Only the hash is kept: the token is a bearer secret that cancels
    // the booking, so a database read must not yield a working link. Null until a link is issued.
    public const int PersonalLinkHashLength = 64;

    public string? PersonalLinkHash { get; private set; }

    // #9373 (DEC-396 item 7) — what the payment provider gets instead of the personal link: a one-time key for the way back from its
    // checkout. Only the key's hash is kept, with the personal token sealed by the host (the token itself is kept only as a hash, so
    // the exchange cannot recompute it) and the moment the key stops working. ReturnedAtUtc is the server's own record that the guest
    // came back from the provider — the page derives «Не вдалося» from it, never from a query a stranger can type.
    public const int ReturnKeyHashLength = 64;
    public const int MaxSealedTokenLength = 1024;

    public string? ReturnKeyHash { get; private set; }

    public string? ReturnKeySealedToken { get; private set; }

    public DateTimeOffset? ReturnKeyExpiresAtUtc { get; private set; }

    public DateTimeOffset? ReturnedAtUtc { get; private set; }

    // DEC-297 / #10532 — the SMS with the link of a PAID guest booking carries the very token the guest already holds on screen and in the calendar, so
    // the token cannot be reissued (that retires the old link). It is kept here sealed by the host, from the moment the guest goes to the checkout until
    // the settled payment's SMS is sent or has nothing to send to, and then erased: it is a bearer secret and lives only that long.
    public string? PaidLinkSealedToken { get; private set; }

    // #7675 / DEC-355 item 11 — what the student writes at the booking, for the LEADER of the class and nobody
    // else. A new thing: NOT the CRM `Client.PrivateNote` (the studio's own note about a client), which is not
    // shown in a class roster and is not this. Personal data: it is described into the export by
    // BookingStudentNoteSet, erased with the client (ClientDataErased) or the account, and it is carried by NO
    // read model that the space or another student reaches — the only reader is GetSlotStudentNotesHandler.
    public string? StudentNote { get; private set; }

    // #3643 — which BILLING mode this trial claim was made under. Meaningful only when IsTrial is true;
    // false for both "not a trial" and "a Free-mode trial" — the two are already told apart by IsTrial
    // itself, so this field only needs to add the one further distinction billing cares about. Deliberately
    // NOT the raw price: Booking must not reach Payments, and the price is Payments' state to change without
    // this aggregate's involvement (a studio may reprice its trial after this booking was claimed).
    public bool IsDiscountedTrial { get; private set; }

    // DEC-394 (#9279) — an INVITATION is a Requested booking the TEACHER set for the student on the teacher's own class. Two recorded facts:
    // who invited and until when the student may answer. Both are null for every ordinary booking. The seat is held while the invitation is open
    // (Requested, deadline in the future); the student alone moves it on (AcceptInvitation / DeclineInvitation), the teacher may withdraw it, and
    // the deadline lapses it (ExpireInvitation) — none of those raises BookingCancelled, which carries refunds and waitlist offers.
    public Guid? InvitedByActorId { get; private set; }

    public DateTimeOffset? InviteExpiresAtUtc { get; private set; }

    public bool IsInvitation => InvitedByActorId is not null;

    public bool IsOpenInvitation => IsInvitation && Status == BookingStatus.Requested;

    // D52-X69 (#12188) — a TRANSFER PROPOSAL is the same held seat with two more facts: the booking being moved (it stays as it was until the person agrees) and
    // the person who answers (the booking's subject may be a CRM client, who answers through the account linked to it). Both null for everything else. The
    // invitation facts above are reused (inviter = the host who proposes, deadline = 2 h before the ORIGINAL class), so the capacity count and the sweep see it too;
    // what differs is the events it raises and that no invitation reader or handler may treat it as an invitation of a teacher.
    public Guid? TransferFromBookingId { get; private set; }

    public Guid? TransferAnswerActorId { get; private set; }

    public bool IsTransferProposal => TransferFromBookingId is not null;

    // D52-X69 (#7678; board EventMoveStudent) — what the host wrote to the person beside the proposal. Personal text: it lives only while the proposal waits for
    // an answer, and goes with the person's erasure as the student's note does.
    public const int MaxTransferMessageLength = 500;

    public string? TransferMessage { get; private set; }

    public bool IsOpenTransferProposal => IsTransferProposal && Status == BookingStatus.Requested;

    // The person answers at least this long before the original class begins (D52-X69 item 1); with less left, nothing is proposed.
    public static readonly TimeSpan TransferAnswerLead = TimeSpan.FromHours(2);

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();


    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private Booking() { }

    private Booking(BookingId id, TenantId? tenantId, BookingSubject subject, SlotId slotId, DateTimeOffset requestedAtUtc, AttributionInfo? attribution, Guid? membershipId)
    {
        // DEC-119 (amended by DEC-276) — the one coherence half that holds for EVERY booking, guarded at
        // the single construction boundary so no factory can bypass it: a Client subject must have a tenant
        // (equivalently, a tenant-less booking is always a PlatformActor). The other half — an actor subject
        // may carry a tenant only on a practitioner's slot — needs the slot's owner kind, which this
        // aggregate cannot see, so CreateForActorOnTenantSlot guards it. EF materialization uses the
        // parameterless constructor, not this one, so legacy rows never reach this check.
        if (subject.Kind == BookingSubjectKind.Client && tenantId is null)
        {
            throw new InvalidOperationException("booking.client_subject_requires_tenant");
        }

        Id = id;
        TenantIdOrNull = tenantId;
        SubjectKind = subject.Kind;
        SubjectId = subject.Id;
        SlotId = slotId;
        RequestedAtUtc = requestedAtUtc;
        Status = BookingStatus.Requested;
        Attribution = attribution;
        MembershipId = membershipId;
    }

    // #7370 — what a class's format allows. An in-person-only class fixes InPerson and an online-only one fixes Online, so a
    // request for the other mode is refused rather than quietly ignored; a hybrid class has no default for a self-service
    // booker, who must say. `hybridFallback` is for a booking made FOR the person (a walk-in, a teacher's invitation), where
    // the booker did not choose: it is only read for a hybrid class and is changeable later.
    private static AttendanceMode ResolveAttendanceMode(ClassFormat slotFormat, AttendanceMode? requested, AttendanceMode? hybridFallback = null)
    {
        switch (slotFormat)
        {
            case ClassFormat.InPerson:
                return requested is AttendanceMode.Online
                    ? throw new InvalidOperationException("booking.attendance_mode_not_offered")
                    : AttendanceMode.InPerson;
            case ClassFormat.Online:
                return requested is AttendanceMode.InPerson
                    ? throw new InvalidOperationException("booking.attendance_mode_not_offered")
                    : AttendanceMode.Online;
            default:
                return requested ?? hybridFallback ?? throw new InvalidOperationException("booking.attendance_mode_required");
        }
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
    // #6212 — `clientId` carries no PlatformActorId precondition: this aggregate never reads or requires
    // one, so a Subject built from a brand-new, still-unlinked CRM Client (#6213) is exactly as valid a
    // caller here as one built from a Client already linked to a signed-in PlatformActor. Whether the Client
    // is linked is a CRM-module fact this aggregate has no way to observe.
    public static Booking Create(TenantId tenantId, ClientId clientId, SlotId slotId, bool tenantSuspended, bool bookerIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, AttributionInfo? attribution = null, Guid? membershipId = null, bool trialRequested = false, bool hasPriorConfirmedBookingInDiscipline = false, bool tenantBookingClosed = false, bool trialIsDiscounted = false, ClassFormat slotFormat = ClassFormat.InPerson, AttendanceMode? attendanceMode = null, bool slotIsRegularClass = false, BookedThrough? bookedThrough = null, Guid? rescheduledFromBookingId = null, bool movedAfterCancellationDeadline = false, BookingAuthor author = BookingAuthor.Unknown)
    {
        if (tenantSuspended)
        {
            throw new InvalidOperationException("tenant.suspended");
        }

        if (tenantBookingClosed)
        {
            throw new InvalidOperationException("tenant.booking_not_open");
        }

        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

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

        // #11190 (owner 22.11), #11986 (owner 02.12) — the trial price is for an ordinary group class, one-off or recurring; a Masterclass and an Individual session are always the full price. The caller reports the slot's kind (Booking cannot
        // reference Scheduling) and `slotIsRegularClass` defaults to false, so a caller that asks for a trial without saying the slot is a class is refused here, whatever its own lookup answered: the guard against a forged request.
        if (trialRequested && !slotIsRegularClass)
        {
            throw new InvalidOperationException("trial.not_eligible_for_event_type");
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

        var mode = ResolveAttendanceMode(slotFormat, attendanceMode);
        var subject = BookingSubject.OfClient(clientId);
        var booking = new Booking(BookingId.New(), tenantId, subject, slotId, nowUtc, attribution, membershipId) { AttendanceMode = mode, BookedThrough = bookedThrough, RescheduledFromBookingId = rescheduledFromBookingId, MovedAfterCancellationDeadline = movedAfterCancellationDeadline, Author = author };
        booking.AddEvent(new BookingCreated(tenantId, booking.Id, subject, slotId, nowUtc, AttendanceMode: mode));

        if (trialRequested)
        {
            booking.IsTrial = true;
            booking.IsDiscountedTrial = trialIsDiscounted;
            booking.AddEvent(new TrialClassClaimed(tenantId, booking.Id, subject, slotId, nowUtc, trialIsDiscounted));
        }

        return booking;
    }

    // #7328 / DEC-211 item 6 — «Прийшла без запису»: the conductor admits a person to a class that is already
    // under way, so the one guard Create() holds that cannot apply here is the start-time one. A separate,
    // named factory rather than a flag on Create() (the #3067 lesson): the opt-out is visible at every call
    // site. What stays is what is a property of the slot or the studio — suspension, the instructor rule,
    // the slot being open; capacity and duplicates are Confirm()'s. What goes is what describes a SELF-service
    // booker: the email/phone confirmation gates, the public-intake switch and the trial claim. The conductor
    // acts for a person who may have no account at all.
    public static Booking CreateForWalkIn(TenantId tenantId, ClientId clientId, SlotId slotId, bool tenantSuspended, bool bookerIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset nowUtc, Guid? membershipId = null, ClassFormat slotFormat = ClassFormat.InPerson)
    {
        if (tenantSuspended)
        {
            throw new InvalidOperationException("tenant.suspended");
        }

        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

        if (!slotStatusIsBookingOpen)
        {
            throw new InvalidOperationException("booking.slot_not_open_for_booking");
        }

        // The conductor admits a person who is standing there: on a hybrid class that is the hall.
        var mode = ResolveAttendanceMode(slotFormat, requested: null, hybridFallback: AttendanceMode.InPerson);
        var subject = BookingSubject.OfClient(clientId);
        var booking = new Booking(BookingId.New(), tenantId, subject, slotId, nowUtc, attribution: null, membershipId) { Source = BookingSource.WalkIn, AttendanceMode = mode, Author = BookingAuthor.Host };
        booking.AddEvent(new BookingCreated(tenantId, booking.Id, subject, slotId, nowUtc, BookingSource.WalkIn, mode));

        return booking;
    }

    // DEC-119/#5158 — the venue-less (DEC-107/hoteling) counterpart to Create() above. Deliberately a
    // separate, much smaller factory rather than a parameter added to Create(): tenant-suspended,
    // tenant-booking-closed, trial eligibility, membership and email/phone confirmation are all tenant
    // concepts with no venue-less equivalent in this feature's scope (#5126 records ClientBase
    // participation only — trials/memberships/payments for a hoteling event are untouched, out of
    // scope). The universal guards (instructor-cannot-book-own-class, slot-must-be-open, class-not-yet-
    // started) still apply — they are properties of the SLOT, not of tenancy.
    //
    // Who may call this and how the participant's own PlatformActorId is resolved is #5159's scope, not
    // this aggregate's: Booking must not reference Platform/Auth, so the caller resolves the acting
    // person's identity, exactly as Create()'s own callers resolve ClientId today.
    public static Booking CreateForVenuelessEvent(PlatformActorId participantActorId, SlotId slotId, bool bookerIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, AttributionInfo? attribution = null, ClassFormat slotFormat = ClassFormat.InPerson, AttendanceMode? attendanceMode = null, Guid? teacherMembershipId = null, BookingAuthor author = BookingAuthor.Unknown)
    {
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

        return CreateActorBooking(participantActorId, tenantOfPlace: null, slotId, slotStatusIsBookingOpen, slotStartUtc, nowUtc, attribution, slotFormat, attendanceMode, teacherMembershipId, author);
    }

    // #7480 / DEC-276 items 2–4 — a booking of a slot a PRACTITIONER owns that sits in a studio's LEASED
    // hall (DEC-109: ScheduleSlot's Owner and TenantId are already independent). The subject is the
    // student's PlatformActor — no studio CRM Client is minted — yet the booking keeps the tenant of the
    // PLACE, so the studio's own tenant-scoped machinery (the hall's day, the outbox tenant stamp) still
    // sees it. This is the third combination DEC-276 opens over DEC-119's single axis.
    //
    // slotOwnerIsPractitioner is REQUIRED and guarded, never defaulted — the #3067/#2719 lesson this file
    // repeats. An actor subject is legitimate here ONLY because a practitioner owns the slot; a studio's
    // own class must mint a Client through Create(), and routing its booking to an actor subject would be
    // the CRM-capture DEC-276 forbids, inverted. Booking must not reference Scheduling, so the caller
    // resolves the owner kind exactly as it resolves bookerIsSlotInstructor, and a test pins the refusal.
    public static Booking CreateForActorOnTenantSlot(PlatformActorId participantActorId, TenantId tenantOfPlace, SlotId slotId, bool slotOwnerIsPractitioner, bool bookerIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, AttributionInfo? attribution = null, ClassFormat slotFormat = ClassFormat.InPerson, AttendanceMode? attendanceMode = null, Guid? teacherMembershipId = null, BookingAuthor author = BookingAuthor.Unknown)
    {
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(bookerIsSlotInstructor);

        if (!slotOwnerIsPractitioner)
        {
            throw new InvalidOperationException("booking.actor_subject_requires_practitioner_slot");
        }

        return CreateActorBooking(participantActorId, tenantOfPlace, slotId, slotStatusIsBookingOpen, slotStartUtc, nowUtc, attribution, slotFormat, attendanceMode, teacherMembershipId, author);
    }

    // The shared construction of an actor-subject booking — venue-less (tenantOfPlace is null) or on a
    // practitioner's leased-hall slot (tenantOfPlace is the studio's). The universal guards are properties
    // of the SLOT, not of tenancy, so both actor factories hold them; the tenant-of-place and the
    // owner-kind are the only things that differ, and each public factory supplies or guards its own.
    private static Booking CreateActorBooking(PlatformActorId participantActorId, TenantId? tenantOfPlace, SlotId slotId, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, AttributionInfo? attribution, ClassFormat slotFormat, AttendanceMode? attendanceMode, Guid? teacherMembershipId, BookingAuthor author)
    {
        if (!slotStatusIsBookingOpen)
        {
            throw new InvalidOperationException("booking.slot_not_open_for_booking");
        }

        if (nowUtc >= slotStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        var mode = ResolveAttendanceMode(slotFormat, attendanceMode);
        var subject = BookingSubject.OfActor(participantActorId);
        var booking = new Booking(BookingId.New(), tenantOfPlace, subject, slotId, nowUtc, attribution, membershipId: null) { AttendanceMode = mode, TeacherMembershipId = teacherMembershipId, Author = author };
        booking.AddEvent(new BookingCreated(tenantOfPlace, booking.Id, subject, slotId, nowUtc, AttendanceMode: mode));

        return booking;
    }

    // DEC-394. The teacher may invite only to a class they OWN (slotOwnerIsTeacher — Booking cannot see Scheduling, the caller resolves it, like
    // slotOwnerIsPractitioner above) and never themselves. The deadline must fall before the class starts. No BookingCreated: see BookingInvited.
    public static Booking InviteStudent(PlatformActorId teacherActorId, PlatformActorId studentActorId, TenantId? tenantOfPlace, SlotId slotId, bool slotOwnerIsTeacher, bool studentIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, DateTimeOffset expiresAtUtc, ClassFormat slotFormat = ClassFormat.InPerson)
    {
        // #6379 — a class's own instructor is never handed a seat in it, the owner's invitation of a co-leader included; the caller resolves it.
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(studentIsSlotInstructor);

        if (teacherActorId == studentActorId)
        {
            throw new InvalidOperationException("booking.cannot_invite_self");
        }

        if (!slotOwnerIsTeacher)
        {
            throw new InvalidOperationException("booking.invitation_requires_own_class");
        }

        if (!slotStatusIsBookingOpen)
        {
            throw new InvalidOperationException("booking.slot_not_open_for_booking");
        }

        if (nowUtc >= slotStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        if (expiresAtUtc <= nowUtc || expiresAtUtc > slotStartUtc)
        {
            throw new InvalidOperationException("booking.invitation_deadline_invalid");
        }

        var booking = new Booking(BookingId.New(), tenantOfPlace, BookingSubject.OfActor(studentActorId), slotId, nowUtc, attribution: null, membershipId: null)
        {
            Author = BookingAuthor.Host,
            InvitedByActorId = teacherActorId.Value,
            InviteExpiresAtUtc = expiresAtUtc,
            AttendanceMode = ResolveAttendanceMode(slotFormat, requested: null, hybridFallback: AttendanceMode.InPerson),
        };
        booking.AddEvent(new BookingInvited(tenantOfPlace, booking.Id, slotId, studentActorId, teacherActorId, expiresAtUtc, nowUtc));

        return booking;
    }

    // D52-X69 (#12188). The host proposes to move a booked person from `fromBookingId` (on a class beginning at `originalStartUtc`) to the class `slotId`. The seat in the
    // new class is held (Requested) until the deadline, 2 h before the original class; the original booking is not touched here. `subject` is the original booking's
    // subject, so the new booking belongs to the same person or client; `answerActorId` is the account that answers — a client with no account cannot, and is moved
    // at once by the old path, so it never reaches this factory. Raises BookingTransferProposed only.
    public static Booking ProposeTransfer(PlatformActorId hostActorId, PlatformActorId answerActorId, BookingSubject subject, BookingId fromBookingId, DateTimeOffset originalStartUtc, TenantId? tenantOfPlace, SlotId slotId, bool studentIsSlotInstructor, bool slotStatusIsBookingOpen, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc, ClassFormat slotFormat = ClassFormat.InPerson, string? message = null)
    {
        SlotParticipationGuard.EnsureBookerIsNotSlotInstructor(studentIsSlotInstructor);

        var text = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (text is { Length: > MaxTransferMessageLength })
        {
            throw new InvalidOperationException("booking.transfer_message_too_long");
        }

        if (!slotStatusIsBookingOpen)
        {
            throw new InvalidOperationException("booking.slot_not_open_for_booking");
        }

        if (nowUtc >= slotStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        var expiresAtUtc = originalStartUtc - TransferAnswerLead;
        if (expiresAtUtc <= nowUtc)
        {
            throw new InvalidOperationException("booking.transfer_too_late");
        }

        var booking = new Booking(BookingId.New(), tenantOfPlace, subject, slotId, nowUtc, attribution: null, membershipId: null)
        {
            Author = BookingAuthor.Host,
            InvitedByActorId = hostActorId.Value,
            InviteExpiresAtUtc = expiresAtUtc,
            TransferFromBookingId = fromBookingId.Value,
            TransferAnswerActorId = answerActorId.Value,
            TransferMessage = text,
            AttendanceMode = ResolveAttendanceMode(slotFormat, requested: null, hybridFallback: AttendanceMode.InPerson),
        };
        booking.AddEvent(new BookingTransferProposed(tenantOfPlace, booking.Id, slotId, fromBookingId, subject, answerActorId, hostActorId, expiresAtUtc, nowUtc));

        return booking;
    }

    // The person's «Погодитись»: the held seat in the new class is confirmed (BookingConfirmed, as for any booking). Moving the money and cancelling the original
    // booking is the caller's step, in the same unit of work as this one's outcome is read.
    public void AcceptTransferProposal(Booking original, int remainingCapacity, DateTimeOffset nowUtc)
    {
        EnsureOpenTransferProposal();
        if (original.Id.Value != TransferFromBookingId || original.Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.transfer_requires_confirmed_booking");
        }

        if (nowUtc >= InviteExpiresAtUtc)
        {
            throw new InvalidOperationException("booking.transfer_expired");
        }

        // A move is the same booking at another time: it keeps the membership it was made against, a trial stays the trial it was (no second «перше заняття», no list price
        // in place of the discounted one), and where the person came from. The trial's own event is not raised again — it was claimed once, on the original.
        TransferMessage = null;
        MembershipId = original.MembershipId;
        IsTrial = original.IsTrial;
        IsDiscountedTrial = original.IsDiscountedTrial;
        Attribution = original.Attribution;
        BookedThrough = original.BookedThrough;
        RescheduledFromBookingId = original.Id.Value;
        Confirm(remainingCapacity, duplicateActiveBooking: false, nowUtc);
    }

    // «Залишити як є»: the person answers no.
    public void DeclineTransferProposal(DateTimeOffset nowUtc)
    {
        EnsureOpenTransferProposal();
        EndInvitation(nowUtc, "transfer_declined");
        TransferMessage = null;
        AddEvent(new BookingTransferDeclined(TenantIdOrNull, Id, SlotId, new BookingId(TransferFromBookingId!.Value), Subject, new PlatformActorId(TransferAnswerActorId!.Value), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
    }

    // «Скасувати пропозицію»: the host takes it back before the person answers.
    public void WithdrawTransferProposal(DateTimeOffset nowUtc)
    {
        EnsureOpenTransferProposal();
        EndInvitation(nowUtc, "transfer_withdrawn");
        TransferMessage = null;
        AddEvent(new BookingTransferWithdrawn(TenantIdOrNull, Id, SlotId, new BookingId(TransferFromBookingId!.Value), Subject, new PlatformActorId(TransferAnswerActorId!.Value), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
    }

    // The sweep's step for a proposal: a no-op (false) for one that is not open or not yet due.
    public bool ExpireTransferProposal(DateTimeOffset nowUtc)
    {
        if (!IsOpenTransferProposal || nowUtc < InviteExpiresAtUtc)
        {
            return false;
        }

        EndInvitation(nowUtc, "transfer_expired");
        TransferMessage = null;
        AddEvent(new BookingTransferExpired(TenantIdOrNull, Id, SlotId, new BookingId(TransferFromBookingId!.Value), Subject, new PlatformActorId(TransferAnswerActorId!.Value), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
        return true;
    }

    // The student's «Прийняти». remainingCapacity is the class's capacity minus every OTHER held seat (confirmed bookings and other open invitations); this
    // invitation's own hold is not counted against it. Confirming raises BookingConfirmed, which is what makes the order of the class, as for any booking.
    public void AcceptInvitation(int remainingCapacity, DateTimeOffset nowUtc)
    {
        EnsureOpenInvitation();
        if (nowUtc >= InviteExpiresAtUtc)
        {
            throw new InvalidOperationException("booking.invitation_expired");
        }

        Confirm(remainingCapacity, duplicateActiveBooking: false, nowUtc);
        Source = BookingSource.TeacherInvitation;
    }

    public void DeclineInvitation(DateTimeOffset nowUtc)
    {
        EnsureOpenInvitation();
        EndInvitation(nowUtc, "invitation_declined");
        AddEvent(new BookingInvitationDeclined(TenantIdOrNull, Id, SlotId, SubjectActorId(), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
    }

    public void WithdrawInvitation(DateTimeOffset nowUtc)
    {
        EnsureOpenInvitation();
        EndInvitation(nowUtc, "invitation_withdrawn");
        AddEvent(new BookingInvitationWithdrawn(TenantIdOrNull, Id, SlotId, SubjectActorId(), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
    }

    // The sweep's step: an invitation whose deadline has passed lapses. A no-op (false) for one that is not open or not yet due — the sweep may meet it twice.
    public bool ExpireInvitation(DateTimeOffset nowUtc)
    {
        if (!IsOpenInvitation || IsTransferProposal || nowUtc < InviteExpiresAtUtc)
        {
            return false;
        }

        EndInvitation(nowUtc, "invitation_expired");
        AddEvent(new BookingInvitationExpired(TenantIdOrNull, Id, SlotId, SubjectActorId(), new PlatformActorId(InvitedByActorId!.Value), nowUtc));
        return true;
    }

    private void EnsureOpenInvitation()
    {
        if (!IsOpenInvitation || IsTransferProposal)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }
    }

    private void EnsureOpenTransferProposal()
    {
        if (!IsOpenTransferProposal)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }
    }

    private void EndInvitation(DateTimeOffset nowUtc, string reasonCode)
    {
        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = reasonCode;
    }

    private PlatformActorId SubjectActorId() => Subject.AsPlatformActorId();

    // #7370 — `remainingCapacity` is the seats left in the pool THIS booking competes for: every seat for a class without a
    // hall-and-room split, the hall's seats (confirmed InPerson bookings only) for a hybrid one. The online part of a hybrid
    // class has no seat limit, so an Online booking on it is never refused for seats — which is why the class's format is a
    // fact the caller reports, like `slotStartUtc` elsewhere: Booking cannot see Scheduling.
    public void Confirm(int remainingCapacity, bool duplicateActiveBooking, DateTimeOffset nowUtc, ClassFormat slotFormat = ClassFormat.InPerson)
    {
        // Only a requested booking is confirmed: a second call would re-stamp ConfirmedAtUtc (the walk-in rollback window runs from it) and raise a second BookingConfirmed.
        if (Status != BookingStatus.Requested)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }

        if (duplicateActiveBooking)
        {
            throw new InvalidOperationException("booking.duplicate_active_booking");
        }

        var seatsApply = !(slotFormat == ClassFormat.Hybrid && AttendanceMode == AttendanceMode.Online);
        if (seatsApply && remainingCapacity <= 0)
        {
            throw new InvalidOperationException("booking.class_is_full");
        }

        Status = BookingStatus.Confirmed;
        ConfirmedAtUtc = nowUtc;
        AddEvent(new BookingConfirmed(TenantIdOrNull, Id, Subject, SlotId, MembershipId, IsTrial, nowUtc, IsDiscountedTrial, AttendanceMode, TeacherMembershipId));
    }

    // D52-X17a (#11261, layer 2) — «Зарахувати» of a payment that arrived after the refusal's grace lapsed: the lapse took the seat back (BookingCancelled, reason `payment_failed`), the money came anyway and the host kept it, so the
    // booking is given back. ONLY a booking the failed payment cancelled is given back — one a person, the host or a class cancellation ended stays ended (booking.not_cancelled_by_failed_payment). A class that has not begun needs a
    // free seat (`remainingCapacity`, counted by the caller as for Confirm); one that has begun is given back without a seat check, the host marks attendance as always (owner, D52-X17a). The same event as a confirmation is raised,
    // so the feed, the roster and the person's own screens, which learn of a booking from BookingConfirmed alone, show it again.
    public void ReinstateAfterLateSettlement(int remainingCapacity, bool classHasBegun, DateTimeOffset nowUtc, ClassFormat slotFormat = ClassFormat.InPerson)
    {
        if (Status == BookingStatus.Confirmed)
        {
            return;
        }

        if (Status != BookingStatus.Cancelled || CancellationReasonCode != "payment_failed")
        {
            throw new InvalidOperationException("booking.not_cancelled_by_failed_payment");
        }

        var seatsApply = !classHasBegun && !(slotFormat == ClassFormat.Hybrid && AttendanceMode == AttendanceMode.Online);
        if (seatsApply && remainingCapacity <= 0)
        {
            throw new InvalidOperationException("booking.class_is_full");
        }

        Status = BookingStatus.Confirmed;
        ConfirmedAtUtc = nowUtc;
        CancelledAtUtc = null;
        CancellationReasonCode = null;
        AddEvent(new BookingConfirmed(TenantIdOrNull, Id, Subject, SlotId, MembershipId, IsTrial, nowUtc, IsDiscountedTrial, AttendanceMode, TeacherMembershipId));
    }

    // #7370 / DEC-233 item 4 — the person changes how they attend a hybrid class, until it starts. Moving to the hall needs a
    // seat of the hall (`remainingInPersonSeats` excludes this booking, which holds none while Online); moving online never
    // needs one. A class that is not hybrid has nothing to choose, and from the start on the choice is read-only.
    public void ChangeAttendanceMode(AttendanceMode newMode, ClassFormat slotFormat, int remainingInPersonSeats, DateTimeOffset slotStartUtc, DateTimeOffset nowUtc)
    {
        if (Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }

        if (slotFormat != ClassFormat.Hybrid)
        {
            throw new InvalidOperationException("booking.attendance_mode_fixed");
        }

        if (nowUtc >= slotStartUtc)
        {
            throw new InvalidOperationException("booking.attendance_mode_change_after_start");
        }

        if (newMode == AttendanceMode)
        {
            return;
        }

        if (newMode == AttendanceMode.InPerson && remainingInPersonSeats <= 0)
        {
            throw new InvalidOperationException("booking.class_is_full");
        }

        var previous = AttendanceMode;
        AttendanceMode = newMode;
        AddEvent(new BookingAttendanceModeChanged(TenantIdOrNull, Id, Subject, SlotId, previous, newMode, nowUtc));
    }

    // #6092, DEC-137 §4/§6 — this module's step of an operator-initiated account merge: a venue-less
    // (PlatformActor-subject) booking's Subject moves onto the survivor. Never called on a Client-subject
    // booking — the caller's repository query (FindByActorSubjectAsync) only ever returns PlatformActor-
    // subject rows, but this guard stays defensive rather than trusting that silently, same discipline as
    // Subject.AsClientId()/AsPlatformActorId() already apply to a mismatched Kind.
    public void MoveSubjectToActor(PlatformActorId survivorActorId, DateTimeOffset nowUtc)
    {
        if (SubjectKind != BookingSubjectKind.PlatformActor)
        {
            throw new InvalidOperationException("booking.subject_not_platform_actor");
        }

        var retiredActorId = PlatformActorId.From(SubjectId);
        SubjectId = survivorActorId.Value;
        AddEvent(new BookingSubjectReassignedOnMerge(Id, survivorActorId, retiredActorId, nowUtc));
    }

    // #7486 / DEC-277 item 5 — the host merged two clients of the space: a booking of the retired client moves onto the survivor.
    // The merge is re-runnable (at-least-once delivery), and a row that already points at the survivor is a no-op.
    public void MoveSubjectToClient(ClientId survivorClientId, DateTimeOffset nowUtc)
    {
        if (SubjectKind != BookingSubjectKind.Client)
        {
            throw new InvalidOperationException("booking.subject_not_client");
        }

        var retiredClientId = new ClientId(SubjectId);
        if (retiredClientId == survivorClientId)
        {
            return;
        }

        SubjectId = survivorClientId.Value;
        AddEvent(new BookingSubjectReassignedOnClientMerge(Id, survivorClientId, retiredClientId, nowUtc));
    }

    // The student's note (#7675). Empty or whitespace clears it. Allowed while the booking stands; a cancelled
    // booking takes none (the person has left, and a note nobody will read must not be a place to put data).
    public void SetStudentNote(string? note, DateTimeOffset nowUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("booking.student_note_not_allowed");
        }

        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is { Length: > MaxStudentNoteLength })
        {
            throw new InvalidOperationException("booking.student_note_too_long");
        }

        if (string.Equals(trimmed, StudentNote, StringComparison.Ordinal))
        {
            return;
        }

        StudentNote = trimmed;
        AddEvent(new BookingStudentNoteSet(TenantIdOrNull, Id, Subject, SlotId, nowUtc, trimmed is not null, trimmed));
    }

    // Erasure (#7675): the person's account or client was erased, and the note goes with it. No event — the
    // personal-data projection is cleared by the erasure instruction itself (IErasesPersonalData), and
    // describing «the note is now gone» would be recording data about the thing being destroyed.
    // #8669: the typed cancellation reason is personal text too, and goes the same way; a system code is kept.
    public bool HoldsPersonalText =>
        StudentNote is not null || TransferMessage is not null || (CancellationReasonCode is not null && !BookingCancellationReasons.IsSystemCode(CancellationReasonCode));

    public void ErasePersonalNote()
    {
        StudentNote = null;
        TransferMessage = null;
        if (CancellationReasonCode is not null && !BookingCancellationReasons.IsSystemCode(CancellationReasonCode))
        {
            CancellationReasonCode = null;
        }
    }

    // True when this instance was cancelled, in this unit of work, after the window (DEC-274 item 2). Read from
    // the event the cancellation raised, so there is no column and no clock to consult; a booking loaded
    // already cancelled raises nothing and answers false.
    public bool CancelledWithoutRefund => DomainEvents.OfType<BookingCancelled>().Any(e => e.WithoutRefund);

    // DEC-274 item 2 (#7474) — inside the window a cancellation is a plain one. AFTER the window it is refused
    // (the default, which every system and host caller keeps) unless the caller states, with
    // allowAfterWindowWithoutRefund, that this is the participant's own cancellation: then it is allowed while
    // the class has not begun, the event says the payment is NOT returned, and the seat is released like any
    // other. There is no paid late cancellation and no new money mechanic — the payment is simply kept.
    public void Cancel(DateTimeOffset nowUtc, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode, bool allowAfterWindowWithoutRefund = false)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
        {
            throw new InvalidOperationException("booking.cancellation_reason_required");
        }

        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        var pastDeadline = nowUtc > classStartUtc - cancellationWindow;
        if (pastDeadline && !allowAfterWindowWithoutRefund)
        {
            throw new InvalidOperationException("booking.cancellation_window_expired");
        }

        // D52-X70 (#12332): the participant's own cancel of a booking they moved after the deadline keeps the payment however early it is.
        var withoutRefund = allowAfterWindowWithoutRefund && (pastDeadline || MovedAfterCancellationDeadline);
        if (withoutRefund && nowUtc >= classStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        var reason = reasonCode.Trim();
        CancellationReasonCode = reason;
        var typed = !BookingCancellationReasons.IsSystemCode(reason);
        AddEvent(new BookingCancelled(
            TenantIdOrNull, Id, Subject, SlotId, nowUtc, typed ? BookingCancellationReasons.Other : reason, withoutRefund, typed ? reason : null));
    }

    // #9046 layer 3 — keeps the hash of a freshly minted token; a second issue replaces it, so a link that was
    // shown on a screen the person no longer holds can be superseded. A cancelled booking has nothing left to
    // authorise.
    public void IssuePersonalLink(string tokenHash)
    {
        if (tokenHash is not { Length: PersonalLinkHashLength })
        {
            throw new InvalidOperationException("booking.personal_link_hash_invalid");
        }

        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("booking.personal_link_requires_active");
        }

        PersonalLinkHash = tokenHash;
    }

    // The booking gives up its address, whatever its status: an archived generation of a stand state hands the token's hash to the next generation, and a cancelled booking cannot take a new link
    // (IssuePersonalLink), so without this the old cancelled booking would keep the hash and the new one would get none. The return key hangs from the link and goes with it. Idempotent.
    public void RevokePersonalLink()
    {
        PersonalLinkHash = null;
        ReturnKeyHash = null;
        ReturnKeySealedToken = null;
        ReturnKeyExpiresAtUtc = null;
        PaidLinkSealedToken = null;
    }

    public void KeepPaidLinkToken(string sealedToken)
    {
        if (sealedToken is not { Length: > 0 and <= MaxSealedTokenLength })
        {
            throw new InvalidOperationException("booking.return_key_token_invalid");
        }

        PaidLinkSealedToken = sealedToken;
    }

    // Idempotent: the outbox delivers at least once.
    public void ForgetPaidLinkToken() => PaidLinkSealedToken = null;

    // One key per booking: a new checkout replaces the previous key. It is the booking's way back from the provider and nothing else.
    public void IssueReturnKey(string keyHash, string sealedToken, DateTimeOffset nowUtc, TimeSpan lifetime)
    {
        if (keyHash is not { Length: ReturnKeyHashLength })
        {
            throw new InvalidOperationException("booking.return_key_hash_invalid");
        }

        if (sealedToken is not { Length: > 0 and <= MaxSealedTokenLength })
        {
            throw new InvalidOperationException("booking.return_key_token_invalid");
        }

        if (PersonalLinkHash is null)
        {
            throw new InvalidOperationException("booking.return_key_requires_personal_link");
        }

        ReturnKeyHash = keyHash;
        ReturnKeySealedToken = sealedToken;
        ReturnKeyExpiresAtUtc = nowUtc + lifetime;
        // A new checkout begins: the previous return no longer says anything about it.
        ReturnedAtUtc = null;
    }

    // Valid once: whatever the outcome the key is spent. Returns the sealed token only while the key lives.
    public string? ConsumeReturnKey(DateTimeOffset nowUtc)
    {
        var sealedToken = ReturnKeySealedToken;
        var live = ReturnKeyExpiresAtUtc is { } expires && nowUtc < expires;
        ReturnKeyHash = null;
        ReturnKeySealedToken = null;
        ReturnKeyExpiresAtUtc = null;
        if (!live)
        {
            return null;
        }

        ReturnedAtUtc = nowUtc;
        return sealedToken;
    }

    // #6591 — the class itself was cancelled by whoever runs it, so the participant's own cancellation
    // window is beside the point: nobody chose to leave, and refusing here would strand a Confirmed booking
    // on a class that will never happen. Idempotent (outbox delivery is at-least-once), and it raises the
    // same BookingCancelled every consumer already reads — refund, participant notice — under a reason code
    // consumers can tell apart from a person cancelling.
    public void ChooseClassCancelOutcome(ClassCancelOutcome outcome)
    {
        if (Status == BookingStatus.Cancelled)
        {
            throw new InvalidOperationException("booking.class_cancel_outcome_after_cancellation");
        }

        // A membership belongs to a CRM client; a person who booked as a platform actor has none in this place, so
        // the only thing their payment can become is a refund.
        if (outcome != Entities.ClassCancelOutcome.Refund && SubjectKind != BookingSubjectKind.Client)
        {
            throw new InvalidOperationException("booking.class_cancel_outcome_needs_client");
        }

        ClassCancelOutcome = outcome;
    }

    // #12188 / D52-X65 item 2 — the space cancels this one booking («Скасувати її запис»). Window-free like CancelBecauseClassCancelled, because she did not choose to
    // leave; refused once the class has begun, as every cancellation is. The event never says WithoutRefund: the consumers return the money and the visit. Idempotent.
    public void CancelBySpace(DateTimeOffset nowUtc, DateTimeOffset classStartUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (nowUtc >= classStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.CancelledBySpace;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.CancelledBySpace));
    }

    public void CancelBecauseClassCancelled(DateTimeOffset nowUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.ClassCancelled;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.ClassCancelled,
            ClassCancelOutcome: ClassCancelOutcome));
    }

    // #7486 / DEC-277 item 5 — the host merged two clients and this booking is the one of the two for the same class that does NOT stay (the paid one stays; both or neither
    // paid: the survivor's). Window-free like CancelBecauseClassCancelled, because nobody chose to leave. Only a client's booking can be a merge duplicate. Idempotent. The
    // event carries the system code MergeDuplicate, which the consumers read: the seat goes to the waitlist, the payment is kept (it moves to the booking that stays) and
    // nobody is told that «someone gave back a seat».
    public void CancelBecauseMergeDuplicate(DateTimeOffset nowUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (SubjectKind != BookingSubjectKind.Client)
        {
            throw new InvalidOperationException("booking.merge_duplicate_needs_client");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.MergeDuplicate;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.MergeDuplicate));
    }

    // #8674 / DEC-137 §6 (O2) — the account merge: this booking is the retired person's seat of a class the survivor already holds, so it is the one that does not move. Window-free,
    // because nobody chose to leave, but refused once the class has begun: a seat of a class that took place is history and stays where it is (the caller skips it). Only a person's
    // own (PlatformActor) booking can be one. Idempotent. The event carries the system code AccountMergeDuplicate; the seat goes to the queue and the payment is refunded as owed.
    public void CancelBecauseAccountMergeDuplicate(DateTimeOffset nowUtc, DateTimeOffset classStartUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (SubjectKind != BookingSubjectKind.PlatformActor)
        {
            throw new InvalidOperationException("booking.account_merge_duplicate_needs_actor");
        }

        if (nowUtc >= classStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.AccountMergeDuplicate;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.AccountMergeDuplicate));
    }

    // #7328 — the compensation for a walk-in admission that failed after its booking was made (the presence
    // mark was refused). Window-free like CancelBecauseClassCancelled, because the walk-in's own moment is
    // past any cancellation deadline — and for that reason NOT a general bypass: it answers only for a
    // booking confirmed a moment ago AND made as a walk-in, so it cannot be used to undo an ordinary booking.
    // Idempotent. A distinct reason code lets consumers tell it from a person cancelling.
    public static readonly TimeSpan WalkInRollbackWindow = TimeSpan.FromMinutes(5);

    public void CancelBecauseWalkInAdmissionFailed(DateTimeOffset nowUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (Source != BookingSource.WalkIn || Status != BookingStatus.Confirmed || ConfirmedAtUtc is not { } confirmedAt || nowUtc - confirmedAt > WalkInRollbackWindow)
        {
            throw new InvalidOperationException("booking.walk_in_rollback_not_allowed");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.WalkInAdmissionFailed;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.WalkInAdmissionFailed));
    }

    // #7921 / DEC-362 — a walk-in booking nobody marked present, which the host chose to cancel from «Walk-in без відмітки». That item exists only ten minutes after the booking, so
    // the five-minute window of CancelBecauseWalkInAdmissionFailed is closed by then — by design: that rollback is automatic and must not undo a booking whose money may be
    // involved, while this one is the host's own decision. The reason and the event are the same ones: the admission did not complete, and the person is told nothing.
    // Only a walk-in that still stands; idempotent, like every cancel here.
    public void CancelBecauseWalkInLeftUnmarked(DateTimeOffset nowUtc)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (Source != BookingSource.WalkIn || Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.walk_in_rollback_not_allowed");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = BookingCancellationReasons.WalkInAdmissionFailed;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, BookingCancellationReasons.WalkInAdmissionFailed));
    }

    // DEC-236 item 5 / #7385 — the class this booking was made for was an in-person one in a hall and has since been moved online. The student may
    // leave, outside the ordinary participant window, because what they signed up for changed; the refund and the restored visit follow from
    // the BookingCancelled every consumer already reads, under a reason code they can tell apart.
    //
    // Offered only to a booking made BEFORE the move (someone who booked the online class knew what it was), only while it stands, and only before the
    // class starts. Booking cannot see Scheduling, so the caller reports when the slot was moved (`null` = it never was) and the aggregate decides — the
    // split Cancel makes for the class start. Idempotent: outbox and double-tap deliveries are at least once.
    public void CancelBecauseClassMovedOnline(DateTimeOffset nowUtc, DateTimeOffset classStartUtc, DateTimeOffset? slotMovedOnlineAtUtc)
        => CancelBecauseHostChangedTheClass(
            nowUtc, classStartUtc, slotMovedOnlineAtUtc, BookingCancellationReasons.MovedOnline,
            "booking.class_not_moved_online", "booking.booked_after_class_moved_online");

    // DEC-255 D21-S5/K10 / #7427 — the second member of the family «заняття змінено хостом»: the leader the student booked with was replaced. Same rules as
    // CancelBecauseClassMovedOnline — only a booking made BEFORE the change (someone who booked after knew who leads), only while it stands, only before the class
    // starts, idempotent — under a reason code consumers can tell apart. The caller reports when the slot's leader was last replaced (`null` = never).
    public void CancelBecauseLeaderReplaced(DateTimeOffset nowUtc, DateTimeOffset classStartUtc, DateTimeOffset? slotLeaderReplacedAtUtc)
        => CancelBecauseHostChangedTheClass(
            nowUtc, classStartUtc, slotLeaderReplacedAtUtc, BookingCancellationReasons.LeaderReplaced,
            "booking.class_leader_not_replaced", "booking.booked_after_leader_replaced");

    private void CancelBecauseHostChangedTheClass(
        DateTimeOffset nowUtc, DateTimeOffset classStartUtc, DateTimeOffset? changedAtUtc, string reasonCode, string notChangedKey, string bookedAfterKey)
    {
        if (Status == BookingStatus.Cancelled)
        {
            return;
        }

        if (changedAtUtc is not { } changedAt)
        {
            throw new InvalidOperationException(notChangedKey);
        }

        if (Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }

        if (RequestedAtUtc >= changedAt)
        {
            throw new InvalidOperationException(bookedAfterKey);
        }

        if (nowUtc >= classStartUtc)
        {
            throw new InvalidOperationException("booking.class_already_started");
        }

        Status = BookingStatus.Cancelled;
        CancelledAtUtc = nowUtc;
        CancellationReasonCode = reasonCode;
        AddEvent(new BookingCancelled(TenantIdOrNull, Id, Subject, SlotId, nowUtc, reasonCode));
    }

    // #6311 — the venue-less counterpart of Cancel: a booking with no studio has nobody to cancel it but
    // the teacher who owns the slot (SlotOwner.Practitioner). Booking cannot see Scheduling, so the caller
    // reports who the slot's owner is and the aggregate decides — the same split Cancel already makes for
    // the class start and the window. The deadline itself is Cancel's, unchanged: the window is the
    // owner's own setting (PractitionerProfile.CancellationWindowHours), passed in like the studio's is.
    // D52-X70: a venue-less booking is never marked as moved late today (no move without a studio). If such a move appears, this
    // owner's cancel must not inherit the mark's «no refund»: that rule is for the participant's own cancellation only.
    public void CancelAsSlotOwner(
        PlatformActorId actingActorId,
        PlatformActorId? slotOwnerActorId,
        DateTimeOffset nowUtc,
        DateTimeOffset classStartUtc,
        TimeSpan cancellationWindow,
        string reasonCode,
        bool allowAfterWindowWithoutRefund = false)
    {
        if (SubjectKind != BookingSubjectKind.PlatformActor)
        {
            throw new InvalidOperationException("booking.not_venueless");
        }

        if (slotOwnerActorId is not { } owner || owner != actingActorId)
        {
            throw new InvalidOperationException("booking.cancel_not_slot_owner");
        }

        Cancel(nowUtc, classStartUtc, cancellationWindow, reasonCode, allowAfterWindowWithoutRefund);
    }

    // #7475 — the participant's own cancellation of a booking with no studio. Cancel is tenant-agnostic; what
    // this adds is the refusal of a studio booking, which has its own handler keyed by tenant.
    public void CancelAsVenuelessParticipant(
        DateTimeOffset nowUtc,
        DateTimeOffset classStartUtc,
        TimeSpan cancellationWindow,
        string reasonCode,
        bool allowAfterWindowWithoutRefund = false)
    {
        if (SubjectKind != BookingSubjectKind.PlatformActor)
        {
            throw new InvalidOperationException("booking.not_venueless");
        }

        Cancel(nowUtc, classStartUtc, cancellationWindow, reasonCode, allowAfterWindowWithoutRefund);
    }

    // #7368 (DEC-232 item 3) — the person went into the online class through FlowOS. The window check
    // (−30 min … +2 h) and the host/participant distinction live in Scheduling (OnlineJoinDecision) and are
    // composed in Web before this is reached; Booking cannot see Scheduling, so it does not re-check them.
    // What it DOES own: a join may be marked only on a confirmed booking, and only the FIRST one raises the
    // event — a second tap, and an at-least-once redelivery of the command, both fall through silently. Returns
    // true only on that first join, so the caller can skip a pointless SaveChanges on a repeat.
    public bool MarkOnlineJoined(DateTimeOffset nowUtc)
    {
        if (Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.online_join_requires_confirmed");
        }

        if (OnlineJoinedAtUtc is not null)
        {
            return false;
        }

        OnlineJoinedAtUtc = nowUtc;
        AddEvent(new OnlineJoined(TenantIdOrNull, Id, Subject, SlotId, nowUtc));
        return true;
    }

    // Only a held seat of a class with no studio (no tenant, the subject is the person) can be marked: a studio's booking is paid through its order, and a requested or cancelled one holds nothing to pay for.
    // Marking twice keeps the first time — a second tap is not a second fact.
    public void MarkPaidOnSite(DateTimeOffset nowUtc)
    {
        EnsureCanCarryPaidOnSiteMark();
        PaidOnSiteAtUtc ??= nowUtc;
    }

    // Only a held seat carries the choice; a requested or cancelled one holds nothing to settle, so the call leaves it alone. Idempotent.
    public void ChoosePayAtStudio()
    {
        if (Status == BookingStatus.Confirmed)
            PayAtStudioChosen = true;
    }

    // The teacher took the mark back (a mistaken tap): the same booking, the same guards.
    public void ClearPaidOnSite()
    {
        EnsureCanCarryPaidOnSiteMark();
        PaidOnSiteAtUtc = null;
    }

    private void EnsureCanCarryPaidOnSiteMark()
    {
        if (TenantIdOrNull is not null || SubjectKind != BookingSubjectKind.PlatformActor || Status != BookingStatus.Confirmed)
        {
            throw new InvalidOperationException("booking.invalid_transition");
        }
    }

    private void AddEvent(object @event)
    {
        _domainEvents.Add(@event);
    }
}
