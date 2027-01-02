// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;
using System.Linq.Expressions;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// Aggregate root for a single physical gathering and all its role-signatures (DEC-039).
// One occurrence per ScheduleSlot; consistency boundary for presence-key assembly and
// the role-in-act independence invariant (EDGE-001). INullableTenantOwned (DEC-364) — the act
// usually happens inside a studio and is income-relevant to the Host (DEC-039), but an independent
// teacher's class has no studio and so no tenant (#4952). ClassLifecycleSweeper opens such an occurrence for a
// venue-less practitioner-owned slot, behind the default-off release flag Release.Attendance.StudioLessOccurrence;
// the events and readers are null-tenant-aware (#7393).
public sealed class ActOccurrence : INullableTenantOwned, IHasDomainEvents
{
    // Reflection stays meaningful only while the act is fresh; after this window the inbox
    // closes and no new signal may be issued (T3b).
    //
    // #3089 — 48h, measured from `ExpectedEndAt`. It was 24h from `SealedAt`, and re-anchoring without
    // re-sizing would have SHORTENED it in wall-clock terms for every timeout-sealed act: those seal up to
    // 24h after opening, so the old window could start a full day after the class. 48h from the end of the
    // class keeps an evening class reachable two evenings later.
    public static readonly TimeSpan ReflectionWindow = TimeSpan.FromHours(48);

    private readonly List<object> _domainEvents = [];
    private readonly List<ParticipantPart> _parts = [];
    private readonly List<IssuedTrustSignal> _issuedSignals = [];
    private readonly List<ComposedTrustLedgerEdge> _composedLedgerEdges = [];
    private readonly List<FinishedReflection> _finishedReflections = [];

    public ActOccurrenceId Id { get; private set; }
    // Nullable, EF-mapped storage — present unless the class has no studio (DEC-364). The same shape as Booking.TenantIdOrNull (DEC-119).
    public TenantId? TenantIdOrNull { get; private set; }

    // Backward-compatible view for every tenant-scoped consumer, which is every consumer today: nothing opens an occurrence with no tenant
    // yet, so this cannot throw. It throws loudly — rather than returning a default tenant — for the studio-less occurrence the later
    // slices of #7393 will open, so a consumer that has not been made null-aware fails visibly instead of writing under the wrong tenant.
    [JsonIgnore]
    public TenantId TenantId => TenantIdOrNull
        ?? throw new InvalidOperationException("attendance.tenant_id_not_applicable_for_studioless_occurrence");

    TenantId? INullableTenantOwned.TenantId => TenantIdOrNull;

    public SlotId SlotId { get; private set; }
    // Denormalized from Scheduling.ScheduleSlot.Discipline at Open() (#2093) — mirrors the SlotId
    // correlation pattern: a plain taxonomy slug, never a cross-module type reference. Feeds
    // GetDisciplinePracticeDistributionQuery for the aura's per-discipline weighting; null when the
    // slot had no discipline set.
    public string? Discipline { get; private set; }
    // DEC-384 / #7345 — the practices of the class's parts, fixed at Open() like Discipline (a later edit of the slot must not change what
    // this occurrence credited): the distinct disciplines in the order of the parts, the first being Discipline. EMPTY for a class of one
    // practice (every occurrence before this existed, and every one-part class), which is read through CreditedDisciplines as just Discipline,
    // so nothing stored for an ordinary class differs from before. A plain taxonomy slug each, never a Scheduling type.
    public IReadOnlyList<string> PracticedDisciplines { get; private set; } = [];

    // What attending this class credits, once each: the practices of its parts, or the one Discipline when it has none, or nothing when the slot named no
    // practice (mastery is per discipline — there is nothing to guess).
    [JsonIgnore]
    public IReadOnlyList<string> CreditedDisciplines =>
        PracticedDisciplines.Count > 0 ? PracticedDisciplines
        : string.IsNullOrWhiteSpace(Discipline) ? []
        : [Discipline];
    public OccurrenceStatus Status { get; private set; } = OccurrenceStatus.Open;
    // DEC-059 — OccurrenceTimeoutService's 24h grace window is measured from here (an approximation of
    // "slot end-time + 24h" that keeps the timeout self-contained within Attendance; Attendance never
    // references Scheduling's slot-end timestamp directly).
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? SealedAt { get; private set; }

    // #3087 — when this class was MEANT to end, denormalized at Open() by the caller that already knows it.
    // Same pattern as `Discipline` (#2093): a plain value, never a cross-module type reference, so
    // Attendance still holds no dependency on Scheduling. This is the anchor a closing form needs and
    // `OpenedAt` never was — `OpenedAt` says when somebody opened a roster, which under automatic opening
    // is a different fact from when the class finished.
    public DateTimeOffset ExpectedEndAt { get; private set; }

    // #7347 / DEC-229 item 6 — an alarm holds the class, and the time it holds it is not time the host failed to close it. While held, no timeout
    // counts (AlarmHeldSinceUtc is set); once released, the held time is added here and the grace is measured from ExpectedEndAt PLUS it
    // (owner 2026-10-28: the alarm does not eat the closing time). Only the part after ExpectedEndAt counts: the host's closing window opens when the
    // class ends, so an alarm inside the class took none of it. Plain values, never a Scheduling type, so Attendance still holds no dependency on it.
    public DateTimeOffset? AlarmHeldSinceUtc { get; private set; }
    public TimeSpan AlarmHeldTotal { get; private set; }

    // When the latest alarm ended, kept even when nothing was held. Outbox delivery is at-least-once and a failed handler retries on its own, so an
    // «ended» can be handled before its «entered»; a late hold that is not newer than this is that very alarm, already over, and must not stick.
    public DateTimeOffset? AlarmLastReleasedAtUtc { get; private set; }

    // DEC-147 (#6362) — who conducts this class: the class's teacher as it stood when the occurrence opened.
    // An occurrence opens only once the class has begun (the clock sweep and the conduct key both fire from
    // StartUtc), so the value fixed here IS the teacher at the start, and it does not follow a later change
    // to the slot. Null when the class has no teacher with a platform account (DEC-032) and on rows written
    // before this existed: then no single person is named and the host conducts — see EnsureConductor.
    public TrustSubjectRef? Conductor { get; private set; }

    // DEC-255 D21-K9 (#7428) — who led before the host moved the Teacher part, kept for the record. Set once, by the first move:
    // a second move keeps the person the class was first given to, not the previous substitute. Null while the part never moved.
    public TrustSubjectRef? OriginalLeader { get; private set; }

    public IReadOnlyList<ParticipantPart> Parts => _parts.AsReadOnly();
    public IReadOnlyList<IssuedTrustSignal> IssuedSignals => _issuedSignals.AsReadOnly();
    public IReadOnlyList<ComposedTrustLedgerEdge> ComposedLedgerEdges => _composedLedgerEdges.AsReadOnly();
    public IReadOnlyList<FinishedReflection> FinishedReflections => _finishedReflections.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private ActOccurrence() { }

    // The distinct practices of the class's parts (trimmed, case-insensitive), part 0's first. A class of one practice stores nothing (the empty list is
    // "just Discipline"), so an ordinary class is byte-identical to before. The first practice IS Discipline — the slot's own discipline is part 0's — and a list
    // that opens with another is a caller who lost one of them.
    private static IReadOnlyList<string> NormalizePracticed(string? discipline, IReadOnlyList<string>? practiced)
    {
        if (practiced is null)
            return [];

        var distinct = practiced
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(d => d.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (distinct.Count == 0)
            return [];

        if (!string.Equals(distinct[0], discipline?.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("act.practiced_disciplines_disagree");

        return distinct.Count == 1 ? [] : distinct;
    }

    private ActOccurrence(
        ActOccurrenceId id, TenantId? tenantId, SlotId slotId, DateTimeOffset expectedEndAt, string? discipline, TrustSubjectRef? conductor,
        IReadOnlyList<string>? practicedDisciplines)
    {
        Id = id;
        TenantIdOrNull = tenantId;
        SlotId = slotId;
        Discipline = discipline;
        PracticedDisciplines = NormalizePracticed(discipline, practicedDisciplines);
        ExpectedEndAt = expectedEndAt;
        Conductor = conductor;
        OpenedAt = DateTimeOffset.UtcNow;
    }

    // Materialise an occurrence from the pre-signed contract; Host part is laid immediately.
    // discipline denormalizes ScheduleSlot.Discipline at open time (#2093) — the caller (Web
    // composition root) resolves it from Scheduling; Attendance never references Scheduling types.
    //
    // `expectedEndAt` (#3087) is REQUIRED rather than defaulted on purpose. A default would let a caller
    // forget it and leave the occurrence with a closing time that is quietly wrong — and "quietly wrong"
    // is the failure mode this whole epic exists to remove. The compiler naming every call site is the
    // cheapest possible review.
    public static ActOccurrence Open(
        TenantId? tenantId, SlotId slotId, TrustSubjectRef hostSubject, DateTimeOffset expectedEndAt, string? discipline = null,
        TrustSubjectRef? conductor = null, IReadOnlyList<string>? practicedDisciplines = null)
    {
        var occurrence = new ActOccurrence(ActOccurrenceId.New(), tenantId, slotId, expectedEndAt, discipline, conductor, practicedDisciplines);
        occurrence._parts.Add(ParticipantPart.Create(
            ParticipantPartId.New(), ActRole.Host, hostSubject, CommitKind.HostAnchor, hostSubject));
        occurrence._domainEvents.Add(new ActOccurrenceOpened(occurrence.Id, slotId, tenantId, expectedEndAt, DateTimeOffset.UtcNow, conductor));
        return occurrence;
    }

    // #3142 — the CLOCK opened this class, not the host. Identical to Open() except the Host part is laid
    // PENDING, not Present: an occurrence no one touched holds no proof the host was in the room, and
    // laying it Present would let a ghost class with one confederate harvest host trust (epic #3083). The
    // host confirms their part later through the closing form (#3144), the same self-attestation visit any
    // participant uses — so a Pending Host part is the normal resting state of an auto-opened occurrence,
    // exactly as Pending student/teacher parts already are. Open() stays the manual path, where the host
    // IS present by the act of opening the roster.
    //
    // DEC-147 (#6362) — also the path when the class's TEACHER opens the roster: the teacher's act of opening
    // is no proof the host was in the room either, so the host's part rests Pending exactly as it does here.
    public static ActOccurrence OpenOnSchedule(
        TenantId? tenantId, SlotId slotId, TrustSubjectRef hostSubject, DateTimeOffset expectedEndAt, string? discipline = null,
        TrustSubjectRef? conductor = null, IReadOnlyList<string>? practicedDisciplines = null)
    {
        var occurrence = new ActOccurrence(ActOccurrenceId.New(), tenantId, slotId, expectedEndAt, discipline, conductor, practicedDisciplines);
        occurrence._parts.Add(ParticipantPart.CreatePending(
            ParticipantPartId.New(), ActRole.Host, hostSubject, CommitKind.HostAnchor));
        occurrence._domainEvents.Add(new ActOccurrenceOpened(occurrence.Id, slotId, tenantId, expectedEndAt, DateTimeOffset.UtcNow, conductor));
        return occurrence;
    }

    // #3087 — the RULE lives here, the CLOCK does not. Attendance may not read Scheduling's time
    // (DEC-059), and an aggregate that decided its own state from `DateTimeOffset.UtcNow` would be
    // untestable at a boundary and would change under a reader's feet. The composition that owns the clock
    // asks this and then advances the state.
    public bool IsClosing(DateTimeOffset now) => Status == OccurrenceStatus.Open && now >= ExpectedEndAt;

    // Bookkeeping only: no part is resolved, nothing is proved, nothing is trusted. It exists so a surface
    // can ask "is this class over and unsettled" without re-deriving it from timestamps, and so the closing
    // form has one state to key off.
    public void AdvanceToClosing(DateTimeOffset now)
    {
        EnsureNotAbandoned();
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        if (Status == OccurrenceStatus.Closing)
            return;

        if (!IsClosing(now))
            throw new InvalidOperationException("act.occurrence_not_yet_closing");

        Status = OccurrenceStatus.Closing;
        _domainEvents.Add(new OccurrenceClosing(Id, SlotId, TenantIdOrNull, now));
    }

    // #7347 — only a class still being run can be held: a sealed or abandoned record is closed. A second hold is a no-op (a redelivery), and so is
    // one for an alarm that has already ended (see AlarmLastReleasedAtUtc).
    public void HoldForAlarm(DateTimeOffset sinceUtc)
    {
        if (Status is not (OccurrenceStatus.Open or OccurrenceStatus.Closing) || AlarmHeldSinceUtc is not null)
            return;

        if (AlarmLastReleasedAtUtc is { } released && sinceUtc <= released)
            return;

        AlarmHeldSinceUtc = sinceUtc;
    }

    // A release with nothing held adds no time, which is what makes a redelivery safe: the held time is added once, on the release that finds the hold.
    public void ReleaseFromAlarm(DateTimeOffset endedUtc)
    {
        if (AlarmLastReleasedAtUtc is not { } last || endedUtc > last)
            AlarmLastReleasedAtUtc = endedUtc;

        if (AlarmHeldSinceUtc is not { } since)
            return;

        var counted = endedUtc - (since > ExpectedEndAt ? since : ExpectedEndAt);
        if (counted > TimeSpan.Zero)
            AlarmHeldTotal += counted;

        AlarmHeldSinceUtc = null;
    }

    // The class did not happen. NOT the same as sealing with nobody present, which asserts the room was
    // empty — an assertion that carries a presence proof, republishes attendance and can raise trust
    // eligibilities. Abandoning does none of that, because there is nothing to be true about.
    public void Abandon(string reasonCode, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        // #12076 — a moved act is already closed (MarkMoved treats Abandoned the same way): the class went on at another time, it did not fail to happen.
        if (Status is OccurrenceStatus.Abandoned or OccurrenceStatus.Moved)
            return;

        Status = OccurrenceStatus.Abandoned;
        _domainEvents.Add(new OccurrenceAbandoned(Id, SlotId, TenantIdOrNull, reasonCode, now));
    }

    // #7347 / DEC-385 — the class was moved after an alarm: this act, held at the old time, is closed with the outcome Moved. Only a class still being run can be
    // moved (a sealed act is settled); a second call, and a call on an abandoned act, change nothing. Nothing is resolved, proved, credited or debited, and the hold
    // of the alarm that ended the class is dropped with it. The new time opens a new occurrence.
    public void MarkMoved(DateTimeOffset now)
    {
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        if (Status is OccurrenceStatus.Abandoned or OccurrenceStatus.Moved)
            return;

        Status = OccurrenceStatus.Moved;
        AlarmHeldSinceUtc = null;
        _domainEvents.Add(new OccurrenceMoved(Id, SlotId, TenantIdOrNull, now));
    }

    // #8656 — the seal is durable before the visits are drawn, so a failed draw is recorded on the sealed occurrence
    // rather than lost to a log line. A studio-less class (DEC-364) can fail the draw of its teacher's own abonement (#14057).
    public void RecordVisitDrawFailed(Guid attendanceId, Guid membershipId, string reasonCode, DateTimeOffset now, bool teachersAbonement = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reasonCode);

        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");

        _domainEvents.Add(new VisitDrawFailed(Id, SlotId, TenantIdOrNull, attendanceId, membershipId, reasonCode, now, teachersAbonement));
    }

    private void EnsureNotAbandoned()
    {
        if (Status == OccurrenceStatus.Abandoned)
            throw new InvalidOperationException("act.occurrence_abandoned");

        if (Status == OccurrenceStatus.Moved)
            throw new InvalidOperationException("act.occurrence_moved");
    }

    // Teacher is a single-occupant role; repeated call for a different subject is rejected. A Pending
    // teacher placeholder (roster pre-population, #2278) is converted in place rather than duplicated —
    // EnsureSingleOccupantRoleNotTaken only counts Present parts, so a stale Pending part would
    // otherwise survive check-in and still block Seal()'s pending-part guard.
    public void RecordTeacherPresent(TrustSubjectRef teacher, TrustSubjectRef recordedBy, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(recordedBy, actingAsHost);
        EnsureSubjectNotInDifferentRole(teacher, ActRole.Teacher);

        // #3098 — THIS TEACHER MAY ALREADY BE PRESENT, and until self-attestation (#3088) nothing could
        // make that happen before this method ran. Now they can have confirmed themselves, so the host
        // pressing «Присутність» on the roster arrives here to find the part already resolved.
        //
        // Recording it again is CORROBORATION, not a duplicate and not an error: `RecordedBy` moves from
        // nobody to the host, and the evidence becomes Corroborated (#3088). Adding a second part instead
        // would give one teacher two signatures, and throwing — which is what happened before this fix —
        // failed the button exactly for the people conscientious enough to answer first.
        var mine = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && p.Subject == teacher);
        if (mine is { Fulfilment: PartFulfilment.Present })
        {
            mine.HostResolve(PartFulfilment.Present, recordedBy);
            return;
        }

        var pending = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.Pending);
        if (pending is not null)
        {
            pending.MarkPresent(teacher, CommitKind.Booked, recordedBy);
        }
        else
        {
            EnsureSingleOccupantRoleNotTaken(ActRole.Teacher, teacher);
            LayPart(ParticipantPart.Create(ParticipantPartId.New(), ActRole.Teacher, teacher, CommitKind.Booked, recordedBy));
        }

        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Teacher, teacher, CommitKind.Booked, DateTimeOffset.UtcNow));
    }

    // DEC-255 D21-K9 (#7428) — the conductor is fixed at the start (DEC-147), so Scheduling's AssignInstructor does not move the
    // Teacher part of an occurrence already open. The host does, with this: the part, the conduct, and so presence, the trust signal
    // (DEC-245) and mastery (OccurrenceSealedMasteryHandler credits every Present part) go to the person who actually leads, and
    // the person the class was given to is not credited for a class they did not lead. Only the host; `actingAsHost` is the composing
    // layer's answer about Identity roles this aggregate cannot see (a studio may have several hosts), the same split as
    // `actingAsStudioOwner`. A sealed record refuses it. A leader already marked Present stays Present under the host's word for the
    // new one; a part not yet resolved stays Pending for the new leader to confirm.
    public void MoveTeacherPart(TrustSubjectRef newLeader, TrustSubjectRef movedBy, bool actingAsHost, DateTimeOffset now)
    {
        EnsureOpen();
        if (!actingAsHost && HostPart?.Subject != movedBy)
            throw new InvalidOperationException("act.not_host");

        EnsureSubjectNotInDifferentRole(newLeader, ActRole.Teacher);

        var part = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher);
        var previous = part?.Subject ?? Conductor;
        if (previous == newLeader && Conductor == newLeader)
            return;

        if (part is null)
            LayPart(ParticipantPart.CreatePending(ParticipantPartId.New(), ActRole.Teacher, newLeader));
        else
            part.MoveTo(newLeader, movedBy);

        if (previous is { } was && was != newLeader)
            OriginalLeader ??= was;

        Conductor = newLeader;
        _domainEvents.Add(new TeacherPartMoved(Id, SlotId, TenantIdOrNull, previous, newLeader, movedBy, now));
    }

    // N students per group class; CommitKind = Booked or WalkIn. Idempotent per subject. A Pending
    // student placeholder for this exact subject (#2278) is converted in place, same reasoning as
    // RecordTeacherPresent above.
    public void RecordStudentPresent(TrustSubjectRef student, TrustSubjectRef recordedBy, CommitKind commitKind, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(recordedBy, actingAsHost);
        EnsureSubjectNotInDifferentRole(student, ActRole.Student);

        var pending = _parts.FirstOrDefault(p =>
            p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Pending && p.Subject == student);
        if (pending is not null)
        {
            pending.MarkPresent(student, commitKind, recordedBy);
            _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, commitKind, DateTimeOffset.UtcNow));
            return;
        }

        if (_parts.Any(p => p.Role == ActRole.Student && p.Subject == student))
            return;

        LayPart(ParticipantPart.Create(ParticipantPartId.New(), ActRole.Student, student, commitKind, recordedBy));
        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, commitKind, DateTimeOffset.UtcNow));
    }

    // #7327 (D14-T5) — «Усі прийшли»: every STUDENT part still waiting for an answer becomes Present in one step. Returns how many it
    // marked. It is the bulk of RecordStudentPresent and raises the same ParticipantMarkedPresent per part, so the trust-edge and
    // mastery handlers that listen for it need no change.
    //
    // Deliberately narrower than "every Pending part":
    //  * only STUDENT parts - the host's and the teacher's parts are not an attendance list. The host speaks for their own part
    //    (ConfirmOwnPresence), a conducting teacher may not rule on it either way (DEC-147), and the teacher is recorded by
    //    RecordTeacherPresent. A bulk that swept them in would hand the host a Space edge on the teacher's say-so;
    //  * only PENDING parts - a part already Present is left alone, and so is one already NotFulfilled (a no-show the host
    //    ruled on, a disputed presence, a timeout): «Усі прийшли» does not overrule an absence somebody decided;
    //  * a part keeps the commit kind it was laid with (a booked student stays Booked), because the host is confirming a roster, not
    //    changing what each person came as.
    // Idempotent: a second call finds nothing pending and marks nothing. It allows Closing - the moment the roster is being
    // reconciled, which is when the button is pressed - and refuses Sealed and Abandoned, like every roster edit (EnsureOpen).
    public int RecordAllStudentsPresent(TrustSubjectRef recordedBy, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(recordedBy, actingAsHost);

        var now = DateTimeOffset.UtcNow;
        var marked = 0;
        foreach (var pending in _parts.Where(p =>
                     p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Pending && p.Subject.HasValue).ToList())
        {
            var student = pending.Subject!.Value;
            pending.MarkPresent(student, pending.CommitKind, recordedBy);
            _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, pending.CommitKind, now));
            marked++;
        }

        return marked;
    }

    // DEC-148 rule 1 (#6362, proposed) — a person the conductor adds by phone, who CONFIRMED the code sent to
    // that phone. The code is theirs to give, not the conductor's: saying it aloud is the person's own act, the
    // same standing ConfirmOwnPresence gives, so the part is stamped self-attested at the moment they confirmed
    // (Evidence → Corroborated, with the conductor as recorder) and is NOT the dormant host-marked walk-in
    // #3241 describes. The composing layer verifies the code first — as JoinBySelfAttest trusts a verified
    // booking — and the aggregate receives a subject already established by the person's own act.
    //
    // Idempotent per subject: re-adding the same person resolves the part they already hold rather than
    // laying a second one. A Pending booked part becomes Present and stays a booking; a walk-in the picker
    // added (no code) is corroborated; one already corroborated is left as it is.
    //
    // #6398 — membershipId is read by the CALLER, once, the same discipline #3104 established for
    // Booking.MembershipId: it is stamped only when a genuinely NEW walk-in part is laid below. A part that
    // already exists (a Pending booking being confirmed present, or an already-corroborated walk-in) keeps
    // whatever it already carries — a booking's membership lives on Booking.MembershipId, not here, and
    // re-resolving on every call is exactly the trap #3104's comment on the booking path warns against.
    public void AttachConfirmedWalkIn(TrustSubjectRef student, TrustSubjectRef recordedBy, DateTimeOffset confirmedAt, Guid? membershipId = null, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(recordedBy, actingAsHost);
        if (!student.IsPlatformRooted)
            throw new InvalidOperationException("act.walk_in_requires_platform_subject");
        EnsureSubjectNotInDifferentRole(student, ActRole.Student);

        var part = _parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == student);
        if (part is { Fulfilment: PartFulfilment.Present, SelfAttestedAt: not null })
            return;

        if (part is null)
        {
            part = ParticipantPart.Create(ParticipantPartId.New(), ActRole.Student, student, CommitKind.WalkIn, recordedBy, membershipId);
            LayPart(part);
        }
        else if (part.Fulfilment != PartFulfilment.Present)
        {
            part.MarkPresent(student, part.CommitKind, recordedBy);
        }

        part.SelfAttestPresent(confirmedAt);
        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, part.CommitKind, confirmedAt));
    }

    // #3241 — a walk-in the host added by mistake, hard-removed. Only a WALK-IN student part is removable this
    // way (act.only_walk_in_removable): a Booked or self-attested part is a real prior fact (a booking, the
    // person's own word) and is retracted via HostResolvePresence → NotFulfilled, never deleted. A walk-in was
    // never expected, so leaving a NotFulfilled row would assert an absence that means nothing — it simply
    // ceases to exist. Pre-seal only (EnsureOpen), like every roster edit: a sealed record is not rewritten.
    public void RemoveWalkInPart(TrustSubjectRef subject, TrustSubjectRef removedBy, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(removedBy, actingAsHost);

        var part = _parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == subject)
            ?? throw new InvalidOperationException("act.no_expected_part_for_subject");

        if (part.CommitKind != CommitKind.WalkIn)
            throw new InvalidOperationException("act.only_walk_in_removable");

        // #3932 — the "or self-attested" half of the comment above, which the guard did not enforce.
        // ConfirmOwnPresence stamps SelfAttestedAt and leaves CommitKind at WalkIn, so a walk-in who has
        // since vouched for their own presence was still removable on the CommitKind test alone — and that
        // is the one part a host must not be able to delete: corroboration is exactly what wakes the
        // dormant trust edge (#3254/#3089), so removing it destroys the person's own word about a class
        // they demonstrably attended. A mis-added walk-in has said nothing; this one has.
        // Unreachable until #3932 gave walk-ins a way to exist at all, which is why it shipped green.
        if (part.SelfAttestedAt.HasValue)
            throw new InvalidOperationException("act.corroborated_walk_in_not_removable");

        // DEC-148 rule 2 — once the conductor has asked this walk-in to pay, a checkout may exist at a provider,
        // and money can land on it at any later moment (a late callback settles even an expired attempt). Deleting
        // the part would leave that money on an order for a participation that no longer exists. So the part
        // stays, and a mistake is retracted as an absence — money for an absence is then an ordinary refund
        // question, as for a booked no-show. Asking is enough: a settlement never arrives without a request.
        if (part.OwnPaymentRequestedAt.HasValue || part.OwnPaymentSettledAt.HasValue)
            throw new InvalidOperationException("act.walk_in_with_own_payment_not_removable");

        _parts.Remove(part);
        _domainEvents.Add(new WalkInPartRemoved(Id, subject, removedBy, DateTimeOffset.UtcNow));
    }

    // DEC-390 (#9161) — the roster of a SEALED class is correctable, inside the reflection window and only while no trust has moved
    // for the person. Three corrections, each an explicit post-seal twin of its pre-seal method rather than a relaxed EnsureOpen: the
    // pre-seal paths stay refusing a sealed record, and a caller that means to correct says so by name.
    //
    // Who: the conductor, or the owner of the studio — `actingAsStudioOwner` is the composing layer's answer to a question about
    // Identity roles this aggregate cannot see (the same split as IsConductor's host fallback).
    // When: inside IsReflectionWindowOpen — one window for the whole sealed record, anchored on the end of the class (#8664).
    public void RemoveWalkInPartAfterSeal(TrustSubjectRef subject, TrustSubjectRef removedBy, bool actingAsStudioOwner, DateTimeOffset now)
    {
        EnsureMayCorrect(removedBy, actingAsStudioOwner, now);

        var part = OwnPartOf(subject);
        if (part.Role != ActRole.Student || part.CommitKind != CommitKind.WalkIn)
            throw new InvalidOperationException("act.only_walk_in_removable");

        EnsureCorrectable(part);

        _parts.Remove(part);
        _domainEvents.Add(new ParticipantRemovedAfterSeal(Id, TenantIdOrNull, subject, removedBy, now));
    }

    // A person missed at the class, added afterwards: a host-marked walk-in, asleep for reflections and for the ledger until the person
    // corroborates it themselves (#3254, #6366), so adding one raises no trust edge here.
    public void AddWalkInAfterSeal(TrustSubjectRef student, TrustSubjectRef addedBy, bool actingAsStudioOwner, IPresenceProof proof, DateTimeOffset now, Guid? membershipId = null)
    {
        EnsureMayCorrect(addedBy, actingAsStudioOwner, now);
        if (!student.IsPlatformRooted)
            throw new InvalidOperationException("act.walk_in_requires_platform_subject");
        EnsureSubjectNotInDifferentRole(student, ActRole.Student);

        var part = _parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == student);
        if (part is null)
        {
            part = ParticipantPart.Create(ParticipantPartId.New(), ActRole.Student, student, CommitKind.WalkIn, addedBy, membershipId);
            LayPart(part);
            _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, part.CommitKind, now));
            return;
        }

        // An existing part is a booking or an earlier walk-in: marking it present is a flip, with the flip's own guards.
        if (part.Fulfilment == PartFulfilment.Present)
            return;

        HostResolvePresenceAfterSeal(student, PartFulfilment.Present, addedBy, actingAsStudioOwner, proof, now);
    }

    public void HostResolvePresenceAfterSeal(
        TrustSubjectRef subject, PartFulfilment resolution, TrustSubjectRef by, bool actingAsStudioOwner, IPresenceProof proof, DateTimeOffset now)
    {
        if (resolution == PartFulfilment.Pending)
            throw new InvalidOperationException("act.cannot_resolve_to_pending");

        EnsureMayCorrect(by, actingAsStudioOwner, now);
        var part = OwnPartOf(subject);
        if (part.Role != ActRole.Student)
            throw new InvalidOperationException("act.correction_only_for_students");
        if (part.Fulfilment == resolution)
            return;

        EnsureCorrectable(part);

        var was = part.Fulfilment;
        var wasAssembled = proof.TryAssemble(this) is PresenceProofResult.Assembled;
        part.HostResolve(resolution, by);
        _domainEvents.Add(new OccurrencePresenceCorrected(Id, TenantIdOrNull, part.Role, subject, by, was, resolution, now));

        // Present again is a presence the seal never saw: the person is told like any marked-present walk-in, and a part that is not
        // the dormant host-marked kind gets the trust edges the seal would have raised for it.
        if (resolution == PartFulfilment.Present)
        {
            _domainEvents.Add(new ParticipantMarkedPresent(Id, part.Role, subject, part.CommitKind, now));
            if (!IsUncorroboratedHostMarkedWalkIn(part))
                RaiseEligibilitiesAfterPostSealPresence(part, wasAssembled, proof);
        }
    }

    private void EnsureMayCorrect(TrustSubjectRef actor, bool actingAsStudioOwner, DateTimeOffset now)
    {
        EnsureNotAbandoned();
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");
        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.correction_window_closed");
        if (!actingAsStudioOwner)
            EnsureConductor(actor);
    }

    // The three refusals of DEC-390 items 3 and 4, in the order a host can act on them. «Trust has moved» is read from the record, not
    // from the person: their own attestation, a signal issued by or about them, a composed ledger edge, or — because the seal raised its
    // edges at the close — a Present part that is not the dormant host-marked walk-in the seal withheld them from.
    private void EnsureCorrectable(ParticipantPart part)
    {
        if (CorrectionLockOf(part) is { } refusal)
            throw new InvalidOperationException(refusal);
    }

    /// <summary>
    /// Why this part of a sealed record cannot be corrected — the error key <see cref="EnsureCorrectable"/> would throw — or null when it can.
    /// The same question, asked without throwing, so a surface offers a key only where the aggregate will answer it.
    /// </summary>
    public string? CorrectionLockOf(ParticipantPart part)
    {
        var subject = part.Subject;
        if (part.SelfAttestedAt.HasValue
            || (subject is { } s
                && (_issuedSignals.Any(x => x.Signaller == s || x.Subject == s)
                    || _composedLedgerEdges.Any(e => e.From == s || e.To == s)))
            || (part.Fulfilment == PartFulfilment.Present && !IsUncorroboratedHostMarkedWalkIn(part)))
            return "act.correction_trust_moved";

        if (part.Fulfilment == PartFulfilment.Present && part.MembershipId.HasValue)
            return "act.correction_visit_drawn";

        if (part.OwnPaymentRequestedAt.HasValue || part.OwnPaymentSettledAt.HasValue)
            return "act.walk_in_with_own_payment_not_removable";

        return null;
    }

    /// <summary>The last moment a sealed record can be corrected: one reflection window after the class ended.</summary>
    public DateTimeOffset CorrectionWindowEndsAt => ExpectedEndAt + ReflectionWindow;

    /// <summary>
    /// DEC-148 rule 2 — the conductor asks this walk-in to pay for the class. Laid BEFORE any checkout is minted,
    /// so no money can move for a part that does not carry it; from here on the part is not hard-removable
    /// (<see cref="RemoveWalkInPart"/>). Conduct, but not a roster edit: payment may be asked for while the class
    /// runs, while it closes, and after it is sealed (canon, #6362), so there is no status gate. Idempotent.
    /// </summary>
    public void RecordOwnPaymentRequested(ParticipantPartId partId, TrustSubjectRef requestedBy, DateTimeOffset now, bool actingAsHost = false)
    {
        EnsureConductor(requestedBy, actingAsHost);
        WalkInPart(partId).RecordOwnPaymentRequested(now);
    }

    /// <summary>
    /// DEC-148 rule 2 — an order minted for exactly this walk-in was settled by a provider. Stamps the part;
    /// whether that wakes it is decided at read time by <see cref="IsUncorroboratedHostMarkedWalkIn"/>, which
    /// also asks for the conductor's Present mark standing at the seal — so the order of the two facts does
    /// not matter, and a payment landing before, during or after the close all end in the same state.
    ///
    /// <para>Not conduct: no actor, and no status gate. The money lands when the provider says so, which may
    /// be after the seal (owner: «Занятие может быть оплачено и по окончанию, и по закрытию»). Raises no
    /// <see cref="TrustEdgeEligibilityRaised"/> (rule 4): a woken walk-in's edges become OFFERABLE, and still
    /// need a person's signal. Idempotent: the first settlement's instant is kept.</para>
    ///
    /// <para>Addressed by PART, not subject: the order's reference carries the part id, the one handle an
    /// account merge (DEC-137) does not re-point.</para>
    /// </summary>
    public void RecordOwnPaymentSettled(ParticipantPartId partId, DateTimeOffset settledAt)
        => WalkInPart(partId).RecordOwnPaymentSettled(settledAt);

    private ParticipantPart WalkInPart(ParticipantPartId partId)
    {
        // Looked up by part id, not by subject — a distinct key, so a caller is not told «no part for this subject»
        // about a lookup that never named one (review of #6377).
        var part = _parts.FirstOrDefault(p => p.Id == partId)
            ?? throw new InvalidOperationException("act.part_not_found");

        if (part.Role != ActRole.Student || part.CommitKind != CommitKind.WalkIn)
            throw new InvalidOperationException("act.own_payment_only_for_walk_in");

        return part;
    }

    // Contract non-fulfilment fact — a missing part is not a mystery failure (blueprint §2). A matching
    // Pending placeholder (#2278) is converted in place rather than duplicated, same reasoning as
    // RecordTeacherPresent above; RecordPartNotFulfilledCommand's own no-show window gate (attendance
    // window policy) already ensures this is only called once class start has passed.
    public void RecordPartNotFulfilled(TrustSubjectRef recordedBy, ActRole role, TrustSubjectRef? subject = null, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(recordedBy, actingAsHost);
        if (role == ActRole.Host)
            EnsureMayRuleOnHost(recordedBy);

        // INV-ACT-012 — a named subject holds ONE part. Pending converts in place; a repeat on an absence already recorded is
        // the same fact and changes nothing; a part already Present is not overturned here but by HostResolvePresence,
        // which carries the dispute rules (the roster's RetractPresence path).
        if (subject is { } named)
        {
            EnsureSubjectNotInDifferentRole(named, role);
            var held = _parts.FirstOrDefault(p => p.Role == role && p.Subject == named);
            if (held is { Fulfilment: PartFulfilment.NotFulfilled })
                return;
            if (held is { Fulfilment: PartFulfilment.Present })
                throw new InvalidOperationException("act.part_already_present");
        }

        var pending = _parts.FirstOrDefault(p => p.Role == role && p.Fulfilment == PartFulfilment.Pending
            && (subject is null ? p.Subject is null : p.Subject == subject));
        if (pending is not null)
            pending.MarkNotFulfilled(NonFulfilmentSource.Host);
        else
            LayPart(ParticipantPart.CreateNotFulfilled(ParticipantPartId.New(), role, subject));

        _domainEvents.Add(new PartNotFulfilled(Id, role, subject, DateTimeOffset.UtcNow));
    }

    // ── #3088 — the participant's own word, with the host as arbiter ─────────────────────────────────
    //
    // Why this exists at all: until now ONLY the host could resolve a part, so when a host never opened
    // the roster every part stayed Pending, Seal() refused (act.cannot_seal_with_pending_parts), and the
    // entire trust chain behind it died — with no error, on a screen nobody was looking at.
    //
    // #3103 — WHY THIS TOUCHES ONLY ActOccurrence, AND NOT AttendanceRecord. The module carries TWO models
    // of presence, and self-attestation deliberately belongs to one of them. Recorded because the diff
    // cannot say it: a reader later finds two aggregates that both model presence, one aware of
    // self-attestation, with nothing to distinguish a decision from an oversight. (Asked for by the
    // reviewer of #3097 — and it is the same rot that took the "every booking entry point asks it" comment
    // on ScheduleSlot.IsBookableAt, corrected in #3080.)
    //
    //   · ActOccurrence/ParticipantPart is where presence is ESTABLISHED — roles, evidence, the presence
    //     proof, and the trust edges that follow. Self-attestation is a claim about who vouches, so this
    //     is its only home.
    //   · AttendanceRecord is the legacy per-booking record. It has no notion of evidence at all —
    //     Present/NoShow and nothing else — so there is no self-attestation to express in it.
    //   · The bridge runs ONE WAY and only at seal: Seal() republishes AttendanceMarked (DEC-040). See the
    //     comment there — that bridge reaches no consumer today, so nothing may be hung on it.
    //   · An Abandoned occurrence leaves AttendanceRecord untouched, because OccurrenceAbandoned has no
    //     consumer either. An abandoned class asserts nothing about who was present, which is the correct
    //     outcome and is here reached by accident rather than by design — worth knowing before relying on it.
    //
    // AUTHORIZATION IS PRESENCE, NOT TENANCY (#2595). These take the caller's own subject and resolve
    // ONLY that subject's part. A student is a platform user with NO TenantId — FlowOSUser
    // .CreatePlatformUser leaves it null because a person is not owned by a studio (Article II) — so a
    // tenant-claim check anywhere on this path makes the closing form unreachable for every human it is
    // written for. That already happened once: the reflection surface demanded a tenant claim and "had
    // never been opened" by anyone. Having an expected part in this occurrence IS the authorization.

    /// <summary>
    /// «I was there.» Resolves only the caller's own part. Refused with <c>act.non_fulfilment_not_self_correctable</c>
    /// once the host has ruled the part absent: that ruling is the host's word (INV-ACT-009).
    /// </summary>
    public void ConfirmOwnPresence(TrustSubjectRef self, DateTimeOffset now)
    {
        EnsureOpen();
        var part = OwnPartOf(self);
        if (part is { Fulfilment: PartFulfilment.NotFulfilled, NonFulfilmentSource: NonFulfilmentSource.Host })
            throw new InvalidOperationException("act.non_fulfilment_not_self_correctable");

        part.SelfAttestPresent(now);
        _domainEvents.Add(new ParticipantMarkedPresent(Id, part.Role, self, part.CommitKind, now));
    }

    /// <summary>
    /// #7369 (DEC-233) — the participant joined an online class through FlowOS: that is their self-attestation, written
    /// without a form. Unlike <see cref="ConfirmOwnPresence"/> it is a CONSUMER's entry point, so every refusal is a
    /// <c>false</c> and never a throw — an outbox handler that threw would poison the message for its co-subscribers.
    /// It writes nothing when the occurrence is sealed or abandoned, when the subject has no expected part, when the
    /// part already carries a self-attestation (redelivery), or when the HOST has recorded the participant as not there —
    /// the host's word is not overridden by opening a link. CommitKind is untouched: it says where a part came from.
    /// </summary>
    public bool TrySelfAttestFromOnlineJoin(TrustSubjectRef self, DateTimeOffset now)
    {
        if (Status is OccurrenceStatus.Sealed or OccurrenceStatus.Abandoned or OccurrenceStatus.Moved)
            return false;

        var part = _parts.FirstOrDefault(p => p.Subject == self);
        if (part is null || part.SelfAttestedAt.HasValue)
            return false;
        if (part is { Fulfilment: PartFulfilment.NotFulfilled, NonFulfilmentSource: NonFulfilmentSource.Host })
            return false;

        part.SelfAttestPresent(now);
        _domainEvents.Add(new ParticipantMarkedPresent(Id, part.Role, self, part.CommitKind, now));
        return true;
    }

    /// <summary>
    /// «I was not there.» The counterpart that makes confirmation meaningful: if the only button is
    /// «yes», then everyone who did not attend is left with silence, and silence is indistinguishable
    /// from never having opened the form.
    /// </summary>
    public void DeclineOwnPresence(TrustSubjectRef self, DateTimeOffset now)
    {
        EnsureOpen();
        var part = OwnPartOf(self);
        part.SelfAttestAbsent(now);
        _domainEvents.Add(new PartNotFulfilled(Id, part.Role, self, now));
    }

    /// <summary>
    /// #3155 — «I was there», AFTER the class sealed. The clock-driven timeout (#3143) seals a class whose
    /// participants never confirmed, recording each as NotFulfilled — but a Timeout non-fulfilment is the
    /// ABSENCE of a confirmation (DEC-040), not a judgment. Within the reflection window, the participant
    /// may supply the missing confirmation, raising their OWN Timeout-recorded part back to Present.
    ///
    /// <para>It refuses a non-fulfilment the HOST recorded — a roster no-show or an arbiter resolution —
    /// because that is the host's word (#3088 host-as-arbiter, owner ruling Danylo 2026-07-21). The
    /// provenance added in this change is what makes the two tellable apart.</para>
    ///
    /// <para>The proof is re-evaluated: this participant's incident trust edges are raised only if the
    /// occurrence's presence key NOW assembles (DEC-043 — host + at least one other present). A class whose
    /// host never showed grants no trust until the host too confirms; #3089 dormancy then governs whether a
    /// purely-self-attested pair moves any trust at all.</para>
    /// </summary>
    public void SelfAttestAfterSeal(TrustSubjectRef subject, IPresenceProof proof, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");
        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");

        var part = OwnPartOf(subject); // throws act.no_expected_part_for_subject — caller then JoinBySelfAttest
        if (part.Fulfilment == PartFulfilment.Present)
            throw new InvalidOperationException("act.already_present");
        if (part.NonFulfilmentSource != NonFulfilmentSource.Timeout)
            throw new InvalidOperationException("act.non_fulfilment_not_self_correctable");

        var wasAssembled = proof.TryAssemble(this) is PresenceProofResult.Assembled;
        part.SelfAttestPresent(now);
        _domainEvents.Add(new ParticipantMarkedPresent(Id, part.Role, subject, part.CommitKind, now));
        RaiseEligibilitiesAfterPostSealPresence(part, wasAssembled, proof);
    }

    /// <summary>
    /// #3155 — a confirmed booker who was never laid as a part joins the sealed record by self-attesting.
    /// An auto-opened occurrence (#3142) carries only a Pending Host part, so a student has nothing to
    /// <see cref="SelfAttestAfterSeal"/> against; this creates a Present, self-attested Student part for
    /// them. The composing layer verifies the confirmed booking FIRST — the aggregate receives a subject
    /// already established as a real booker, and stands up their part.
    /// </summary>
    public void JoinBySelfAttest(TrustSubjectRef subject, IPresenceProof proof, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");
        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");
        if (_parts.Any(p => p.Subject == subject))
            throw new InvalidOperationException("act.part_already_exists");

        var wasAssembled = proof.TryAssemble(this) is PresenceProofResult.Assembled;
        var part = ParticipantPart.CreatePending(ParticipantPartId.New(), ActRole.Student, subject);
        part.SelfAttestPresent(now);
        LayPart(part);
        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, subject, part.CommitKind, now));
        RaiseEligibilitiesAfterPostSealPresence(part, wasAssembled, proof);
    }

    /// <summary>
    /// #3256 (follow-up to #3254) — «I was there», corroborating a walk-in the HOST marked, AFTER the
    /// class sealed. A host-marked walk-in's part is already <see cref="PartFulfilment.Present"/>, so it
    /// cannot travel through <see cref="SelfAttestAfterSeal"/> (which only raises a Timeout-recorded
    /// NotFulfilled part back to Present, and refuses an already-Present one). Its REFLECTION edges are
    /// dormant (#3254 / #3089): a host marking a walk-in present is the sole source AND the beneficiary, so
    /// <see cref="IsDormant"/> hides the walk-in from every reflection until the walk-in themselves
    /// corroborates it. Pre-seal that is <see cref="ConfirmOwnPresence"/>; this is its post-seal twin.
    ///
    /// <para>Stamping SelfAttestedAt on the walk-in's own Present part flips its <see cref="PresenceEvidence"/>
    /// from HostMarked to Corroborated (RecordedBy is kept), which is the one and only thing that wakes the
    /// dormant reflection edges — <see cref="PendingReflectionEdgesFor"/> now surfaces them. It also raises
    /// the walk-in's own <see cref="TrustEdgeEligibilityRaised"/> edges: since #6366 the seal withholds them
    /// from a sleeping walk-in (the host who marked them is the one the Host edge credits), so this is the
    /// first time they are offered — read from <see cref="PendingLedgerEdges"/>, so an edge already composed
    /// is never raised twice. Owner ruling (Danylo 2026-07-22): yes, a post-seal walk-in corroboration path
    /// should exist, within the reflection window. Outside it, a walk-in who never confirmed stays dormant —
    /// fail-safe: no fabricated trust, only an under-credited real walk-in.</para>
    /// </summary>
    public void CorroborateWalkInAfterSeal(TrustSubjectRef subject, IPresenceProof proof, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");
        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");

        var part = OwnPartOf(subject); // throws act.no_expected_part_for_subject
        // Exactly the dormant case, and nothing else: a Present, host-marked walk-in. A booked part's
        // host-mark already corroborates (its booking is independent evidence); an already self-attested or
        // host-declined part has nothing to wake here. Requiring Present keeps it from resurrecting a
        // host-resolved absence — that is SelfAttestAfterSeal's job, and only for a Timeout non-fulfilment.
        if (part.Fulfilment != PartFulfilment.Present || !IsUncorroboratedHostMarkedWalkIn(part))
            throw new InvalidOperationException("act.not_uncorroborated_host_marked_walkin");

        part.SelfAttestPresent(now); // HostMarked → Corroborated: keeps RecordedBy, adds SelfAttestedAt
        _domainEvents.Add(new ParticipantMarkedPresent(Id, part.Role, subject, part.CommitKind, now));

        // #6366 — the seal withheld this walk-in's ledger edges while they slept; they wake with the walk-in.
        // Only this subject's own edges, and only those not already composed, so nothing is raised twice.
        foreach (var edge in PendingLedgerEdges(proof).Where(e => e.From == subject))
            _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, edge.From, edge.To, edge.EdgeKind));
    }

    // #3155 — raise the trust edges a post-seal presence change makes eligible.
    //
    // Two cases, and getting them apart is the whole point. If the class was ALREADY assembled at seal
    // (host was present), a late joiner adds only their OWN incident edges — the rest were raised at seal.
    // But if the class did NOT assemble at seal (its host was absent, so the seal raised NOTHING) and this
    // change is what FIRST assembles it — a timed-out host confirming — then every present-to-present edge
    // becomes eligible at once, so emit the full set. Emitting only the host's incident edges there would
    // silently drop every student↔teacher edge, which the seal never got to raise. Nothing is raised while
    // the key does not assemble (DEC-043): a class whose host never showed grants no trust.
    private void RaiseEligibilitiesAfterPostSealPresence(ParticipantPart node, bool wasAssembled, IPresenceProof proof)
    {
        if (proof.TryAssemble(this) is not PresenceProofResult.Assembled)
            return;

        if (!wasAssembled)
        {
            EmitEdgeEligibilities();
            return;
        }

        if (!IsEligibleForTrustEdge(node))
            return;

        var host = _parts.FirstOrDefault(p => p.Role == ActRole.Host && IsEligibleForTrustEdge(p));
        var teacher = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && IsEligibleForTrustEdge(p));
        var presentStudents = _parts
            .Where(p => p.Role == ActRole.Student && IsEligibleForTrustEdge(p))
            .Where(p => !IsUncorroboratedHostMarkedWalkIn(p))
            .ToList();

        switch (node.Role)
        {
            case ActRole.Student:
                if (teacher is not null)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, node.Subject!.Value, teacher.Subject!.Value, ActRole.Teacher));
                if (host is not null)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, node.Subject!.Value, host.Subject!.Value, ActRole.Host));
                break;

            case ActRole.Teacher:
                foreach (var student in presentStudents)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, student.Subject!.Value, node.Subject!.Value, ActRole.Teacher));
                if (host is not null)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, node.Subject!.Value, host.Subject!.Value, ActRole.Host));
                break;

            case ActRole.Host:
                foreach (var student in presentStudents)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, student.Subject!.Value, node.Subject!.Value, ActRole.Host));
                if (teacher is not null)
                    _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, teacher.Subject!.Value, node.Subject!.Value, ActRole.Host));
                break;
        }
    }

    /// <summary>
    /// The host settles it. PRE-SEAL ONLY — after sealing the act is a published record, and rewriting
    /// presence under it would change what a trust signal was issued about, after the fact.
    ///
    /// <para>Raises <see cref="PresenceDisputed"/> only when the ruling CONTRADICTS what the participant
    /// said themselves. Agreement is corroboration, not a dispute.</para>
    /// </summary>
    public void HostResolvePresence(
        TrustSubjectRef subject, PartFulfilment resolution, TrustSubjectRef host, DateTimeOffset now, bool actingAsHost = false)
    {
        if (resolution == PartFulfilment.Pending)
            throw new InvalidOperationException("act.cannot_resolve_to_pending");

        EnsureOpen();
        EnsureConductor(host, actingAsHost);
        var part = OwnPartOf(subject);
        if (part.Role == ActRole.Host)
            EnsureMayRuleOnHost(host);
        var selfSaid = part.SelfAttestedAt.HasValue ? part.Fulfilment : (PartFulfilment?)null;

        part.HostResolve(resolution, host);

        if (selfSaid is { } said && said != resolution)
            _domainEvents.Add(new PresenceDisputed(Id, TenantIdOrNull, part.Role, subject, host, said, resolution, now));
    }

    // The part this subject is expected in. Refusing a stranger is the whole authorization: someone with
    // no expected part in this occurrence has nothing here to speak about.
    private ParticipantPart OwnPartOf(TrustSubjectRef subject)
        => _parts.FirstOrDefault(p => p.Subject == subject)
           ?? throw new InvalidOperationException("act.no_expected_part_for_subject");

    // DEC-059 — pre-populates an expected role before the participant checks in (roster
    // pre-population, #2278). Open()/RecordTeacherPresent/RecordStudentPresent do not call it themselves; the
    // commands that open an occurrence do (OpenActOccurrenceCommand, OpenOccurrenceOnScheduleCommand). Gives
    // Seal()'s pending-part guard and the timeout path something real.
    public void ExpectPart(ActRole role, TrustSubjectRef? subject = null)
    {
        EnsureOpen();
        if (subject is { } named)
        {
            EnsureSubjectNotInDifferentRole(named, role);
            if (_parts.Any(p => p.Role == role && p.Subject == named))
                return;
        }

        LayPart(ParticipantPart.CreatePending(ParticipantPartId.New(), role, subject));
    }

    // DEC-059 timeout path — converts every still-Pending part to NotFulfilled (a recorded fact, never
    // a trust evaluation — invariant 3) so an occurrence never blocks sealing indefinitely on a host who
    // never confirmed. Emits the same PartNotFulfilled fact a host-initiated non-fulfilment would.
    public void ResolvePendingPartsAsNotFulfilled()
    {
        EnsureOpen();
        foreach (var pending in _parts.Where(p => p.Fulfilment == PartFulfilment.Pending).ToList())
        {
            pending.MarkNotFulfilled(NonFulfilmentSource.Timeout);
            _domainEvents.Add(new PartNotFulfilled(Id, pending.Role, pending.Subject, DateTimeOffset.UtcNow));
        }
    }

    // #6092, DEC-137 §4/§6 — account-merge re-point, PRE-SEAL ONLY (EnsureOpen: refuses Sealed, allows
    // Closing — same reasoning as every other roster edit here). A Sealed occurrence is a published
    // record and is deliberately out of scope for this step: see the module's own comment on
    // HostResolvePresence for why rewriting presence under a sealed act is refused, and
    // ParticipantSubjectReassignedOnMerge's doc-comment for why the merge does not attempt it either.
    //
    // The retired subject may also be only the conductor or only a recorder here (#8661): both move, with no
    // event and no refusal — the event names a re-pointed part. Refuses if the retired subject holds a part
    // and the survivor already holds one in this SAME occurrence (both identities independently checked into
    // the same still-open roster): a per-row conflict, left for the caller to skip rather than block the
    // whole merge step (DEC-137 §6). Most occurrences a merged person has never touched.
    public void ReassignParticipantSubject(TrustSubjectRef retiredSubject, TrustSubjectRef survivorSubject)
    {
        EnsureOpen();

        var owned = _parts.Where(p => p.Subject == retiredSubject).ToList();
        if (owned.Count > 0 && _parts.Any(p => p.Subject == survivorSubject))
            throw new InvalidOperationException("act.participant_conflict_on_merge");

        foreach (var part in owned)
            part.ReassignSubjectOnMerge(survivorSubject);

        // RecordedBy is an independent axis (who LAID the part, not who it is about) and may separately
        // equal the retired identity — e.g. a self-recorded part, or the retired account having recorded
        // someone else's presence as host/arbiter, without holding any part here itself (#8661).
        foreach (var part in _parts.Where(p => p.RecordedBy == retiredSubject))
            part.ReassignRecordedByOnMerge(survivorSubject);

        // DEC-147 — the conductor is the same person under their surviving identity; left on the retired one,
        // nobody could conduct this class any more.
        if (Conductor == retiredSubject)
            Conductor = survivorSubject;

        if (owned.Count == 0)
            return;

        // #7486 — a tenant-surrogate subject is a CRM Client without an account, so its move is the host's merge of two clients, not an
        // account merge: the event says so, and never carries a client id under the name of an actor.
        var at = DateTimeOffset.UtcNow;
        _domainEvents.Add(retiredSubject.Kind == TrustSubjectKind.TenantSurrogate
            ? new ParticipantSubjectReassignedOnClientMerge(Id, TenantIdOrNull, new ClientId(survivorSubject.Opaque), new ClientId(retiredSubject.Opaque), at)
            : new ParticipantSubjectReassignedOnMerge(
                Id, TenantIdOrNull, PlatformActorId.From(survivorSubject.Opaque), PlatformActorId.From(retiredSubject.Opaque), at));
    }

    // DEC-147 (#6362) — the conductor closes the class («Завершити заняття»). Refused for anyone else.
    //
    // When the conductor is not the host (the teacher runs the class), a host part still Pending is closed as
    // not fulfilled BY TIMEOUT, not left to block the seal and not ruled on by the teacher (owner ruling
    // 2026-09-26): the teacher may not mark the host present — that would hand the host Space edges on the
    // teacher's word — and a Timeout provenance is exactly what lets the host supply their own word afterwards
    // (SelfAttestAfterSeal), whose re-assembly then raises the edges this seal could not.
    public void Seal(TrustSubjectRef sealedBy, IPresenceProof proof, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(sealedBy, actingAsHost);

        var host = HostPart;
        // #14053 — a Host who closes a class somebody else conducts has not said they were in the room, so their own part stays theirs to answer too.
        if (Conductor is not null && host is { Fulfilment: PartFulfilment.Pending } && (host.Subject != sealedBy || sealedBy != Conductor))
        {
            host.MarkNotFulfilled(NonFulfilmentSource.Timeout);
            _domainEvents.Add(new PartNotFulfilled(Id, ActRole.Host, host.Subject, DateTimeOffset.UtcNow));
        }

        SealCore(proof);
    }

    // #12719 — a class with no studio is run by its teacher alone: they are the host and the conductor, and their own «Завершити» is the word «я провів заняття», so a host part
    // still Pending is confirmed by that click before the seal. Only for the teacher closing their own class: anyone else sealing it (the conductor is not the host) meets the rule above.
    public void Seal(TrustSubjectRef sealedBy, IPresenceProof proof, DateTimeOffset now, bool actingAsHost = false)
    {
        EnsureOpen();
        EnsureConductor(sealedBy, actingAsHost);

        if (TenantIdOrNull is null && HostPart is { Fulfilment: PartFulfilment.Pending } host && host.Subject == sealedBy)
            ConfirmOwnPresence(sealedBy, now);

        Seal(sealedBy, proof, actingAsHost);
    }

    // DEC-059 — the clock closes the class (TimeoutSealActOccurrenceHandler), after resolving every Pending part
    // as not fulfilled. No actor: nobody conducted this close, so there is nobody to check.
    public void SealOnTimeout(IPresenceProof proof) => SealCore(proof);

    // Seals the occurrence. Runs IPresenceProof, then emits OccurrenceSealed +
    // per-edge eligibilities + republishes AttendanceMarked (DEC-040 backward compat).
    private void SealCore(IPresenceProof proof)
    {
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        // #3087 — a class that did not happen cannot be sealed into a claim that it did.
        EnsureNotAbandoned();

        // DEC-059 — every part must be resolved (Present or NotFulfilled) before sealing; a still-
        // Pending part means the roster hasn't been reconciled yet. TimeoutSealActOccurrenceCommand
        // calls ResolvePendingPartsAsNotFulfilled first specifically to satisfy this.
        if (_parts.Any(p => p.Fulfilment == PartFulfilment.Pending))
            throw new InvalidOperationException("act.cannot_seal_with_pending_parts");

        var result = proof.TryAssemble(this);
        var assembled = result is PresenceProofResult.Assembled;

        Status = OccurrenceStatus.Sealed;
        SealedAt = DateTimeOffset.UtcNow;

        _domainEvents.Add(new OccurrenceSealed(Id, SlotId, TenantIdOrNull, assembled, SealedAt.Value));

        // DEC-040 — republish AttendanceMarked for the legacy attendance model.
        //
        // #3103 / #3187 — this event REACHES NO CONSUMER today, though the reason has changed since this
        // comment was written. #2544's outbox has since shipped: the interceptor reads DomainEvents off the
        // aggregate INSTANCE (via IHasDomainEvents), so `Ignore(x => x.DomainEvents)` on AttendanceRecord and
        // ActOccurrence is EF mapping hygiene, NOT an opt-out — AttendanceMarked IS now drained to the outbox
        // in this transaction. What is still missing is a CONSUMER: no IOutboxEventHandler subscribes to
        // AttendanceMarked, so the drainer marks it handled-with-no-subscriber and nothing acts on it.
        //
        // Kept, not deleted: the events are correct and now durably carried. But do NOT hang behaviour on
        // this by assuming a listener. It nearly happened during #3096 — wiring membership consumption to
        // AttendanceMarked would have compiled, passed its tests, and silently never deducted a visit,
        // because no handler consumes it. To react, register an IOutboxEventHandler for it (or use the
        // direct composed path, as visit consumption does via ISealedVisitConsumptionPort).
        // #4639 — this republish knows the present STUDENT as a TrustSubjectRef (an actor), never as a
        // CRM ClientId (ADR-0016: a client row is not a person) — there is no client to name here, only
        // an actor, which PersonalDataSubject cannot express either. ClientId stays default: the same
        // IsUnknown convention the backfilled legacy rows use, so Describe correctly reports nobody
        // rather than filing this under an invented or wrong client.
        foreach (var studentPart in _parts.Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present))
            _domainEvents.Add(new AttendanceMarked(TenantIdOrNull, new AttendanceId(studentPart.Id.Value), new BookingId(Id.Value), default, SealedAt.Value, AttendanceStatus.Present, Id));

        if (assembled)
            EmitEdgeEligibilities();
    }

    // Optional per-participant, per-edge signal → drives M6 AppendActEntry via TrustSignalIssued (DEC-044).
    // Persists the issued edge for dedup + the reflection inbox, and is only accepted inside the reflection window (48 h from ExpectedEndAt).
    //
    // It asks for a SEALED act, not for an assembled presence key (DEC-043): the key is not evaluated here —
    // nothing in this method calls IPresenceProof — and the ledger's edge eligibility is still raised at the seal
    // (EmitEdgeEligibilities), so a signal before the seal would name an edge the ledger was never told is eligible,
    // and HostResolvePresence can still rewrite presence under an open act. PendingReflectionEdgesFor does not
    // share the sealed gate (#3089); moving the eligibility to the moment the second end is Present is what would
    // let this one go too, and is a separate change. The key was `act.presence_key_not_assembled` until #8664.
    public void IssueTrustSignal(TrustSubjectRef signaller, TrustSubjectRef subject, ActRole edgeKind, TrustSentiment sentiment, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");

        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");

        var signallerPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == signaller && p.Fulfilment == PartFulfilment.Present);
        if (signallerPart is null)
            throw new InvalidOperationException("act.signaller_not_participant");

        if (subject == signaller)
            throw new InvalidOperationException("act.trust_signal_to_self");

        var subjectPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == subject && p.Fulfilment == PartFulfilment.Present);
        if (subjectPart is null)
            throw new InvalidOperationException("act.subject_not_participant");

        // DEC-057 — a tenant-local surrogate subject (no platform account) cannot receive a trust
        // signal: there is nobody registered for it to move trust toward. Presence is still recorded
        // and Seal() already suppressed their eligibility; this restates that suppression at the
        // signal boundary, which a participant could otherwise reach directly.
        if (!subjectPart.Subject!.Value.IsPlatformRooted)
            throw new InvalidOperationException("act.subject_not_platform_registered");

        // Hard anti-gaming invariant (DEC-042).
        if (signallerPart.Role == ActRole.Student && subjectPart.Role == ActRole.Student)
            throw new InvalidOperationException("act.student_student_edge_forbidden");

        // Nature-match: edgeKind must match the subject's role (Teacher → knowledge; Host → space).
        if (subjectPart.Role != edgeKind)
            throw new InvalidOperationException("act.edge_nature_mismatch");

        // One signal per (signaller, subject, edge) — reflection is a single judgement, not a tally.
        if (_issuedSignals.Any(s => s.Signaller == signaller && s.Subject == subject && s.EdgeKind == edgeKind))
            throw new InvalidOperationException("act.trust_signal_already_issued");

        // The rule that keeps the edge off the form (#3089, #3241) holds for a caller that names the edge itself (#13864). After the repeat, so a retry is still told that its answer was taken.
        if (IsDormant(signallerPart, subjectPart))
            throw new InvalidOperationException("act.trust_edge_dormant");

        _issuedSignals.Add(new IssuedTrustSignal(signaller, subject, edgeKind, sentiment, now));
        _domainEvents.Add(new TrustSignalIssued(Id.Value, signaller, subject, edgeKind, sentiment, now));
    }

    // #13699 — the person answered: they are not asked about this class again, whatever the answer was. «Ні», and «Так» with only some
    // people marked, leave edges with no signal, so the signals alone cannot say that the question is over. A repeat keeps the first time.
    //
    // No part is required: a confirmed booker who never got one (#3164) may answer «Ні» to «Ви були на занятті?», and the booking is
    // checked by the composing layer, as for JoinBySelfAttest.
    public void FinishReflection(TrustSubjectRef self, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");

        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");

        if (!HasFinishedReflection(self))
            _finishedReflections.Add(new FinishedReflection(self, now));
    }

    public bool HasFinishedReflection(TrustSubjectRef self) => _finishedReflections.Any(f => f.Subject == self);

    // Self-only reflection-inbox projection: the edges this participant may still appraise here —
    // inside the reflection window (48 h from ExpectedEndAt, sealed or not — #3089), self present, co-participant present
    // with a platform account (DEC-057), never student↔student (DEC-042), and not already signalled. Empty when nothing is pending or the person has finished (#13699).
    public IReadOnlyList<ReflectionEdge> PendingReflectionEdgesFor(TrustSubjectRef self, DateTimeOffset now)
    {
        if (!IsReflectionWindowOpen(now) || HasFinishedReflection(self))
            return [];

        var selfPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == self && p.Fulfilment == PartFulfilment.Present);
        if (selfPart is null)
            return [];

        var edges = new List<ReflectionEdge>();
        foreach (var part in _parts)
        {
            if (!part.Subject.HasValue || part.Fulfilment != PartFulfilment.Present || part.Subject.Value == self)
                continue;
            // DEC-057 — a tenant-local surrogate has no platform account to receive trust; IssueTrustSignal would refuse it.
            if (!part.Subject.Value.IsPlatformRooted)
                continue;
            if (selfPart.Role == ActRole.Student && part.Role == ActRole.Student)
                continue;
            if (_issuedSignals.Any(s => s.Signaller == self && s.Subject == part.Subject.Value && s.EdgeKind == part.Role))
                continue;
            if (IsDormant(selfPart, part))
                continue;
            edges.Add(new ReflectionEdge(part.Subject.Value, part.Role));
        }

        return edges;
    }

    // #6849/#6854 — the one «is there anybody to reflect on» predicate: another part is Present. A teacher alone
    // at their own class has no co-participant, so the closing form, its notification and its feed door all
    // stay shut for them. Per subject, because a reader who was Present is not their own co-participant.
    public bool HasPresentCoParticipantOf(TrustSubjectRef self)
        => _parts.Any(p => p.Subject != self && p.Fulfilment == PartFulfilment.Present);

    // #3161 — the FEED's counterpart to SelfAttestAfterSeal's guard: true exactly when `self` holds a part
    // the timeout recorded NotFulfilled and the reflection window is still open, so the closing form (#3144)
    // could raise it back to Present (SelfAttestAfterSeal, #3155). Such a part has NO pending reflection
    // edges yet — edges are raised only once the person self-attests present — so PendingReflectionEdgesFor
    // alone would leave a timed-out participant with an email door (#3145) but no feed door.
    //
    // A Host- or SelfDeclared-provenance non-fulfilment is deliberately NOT offered: the host's word is
    // final (#3088 host-as-arbiter) and a self-declared absence is the participant's own «I was not there».
    // The provenance check mirrors SelfAttestAfterSeal's `!= Timeout` refusal one-for-one, so the feed never
    // shows a door the aggregate would then refuse to open.
    public bool IsSelfAttestableBy(TrustSubjectRef self, DateTimeOffset now)
    {
        if (!IsReflectionWindowOpen(now) || HasFinishedReflection(self))
            return false;

        var part = _parts.FirstOrDefault(p => p.Subject == self);
        return part is { Fulfilment: PartFulfilment.NotFulfilled, NonFulfilmentSource: NonFulfilmentSource.Timeout };
    }

    // #3256 — the FEED's counterpart to CorroborateWalkInAfterSeal's guard: true exactly when `self` holds a
    // Present, host-marked walk-in part whose edge is dormant and the reflection window is still open. Such a
    // part gives PendingReflectionEdgesFor NOTHING (its edges are skipped as dormant) and IsSelfAttestableBy
    // nothing (it is Present, not a Timeout non-fulfilment), so without this the walk-in the host marked has
    // no feed door at all — no reflections, no way to activate them. This is the door that lets them
    // corroborate. Mirrors the aggregate guard one-for-one so the feed never offers a door the aggregate
    // would then refuse.
    public bool IsWalkInCorroborableBy(TrustSubjectRef self, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed || !IsReflectionWindowOpen(now))
            return false;

        var part = _parts.FirstOrDefault(p => p.Subject == self);
        return part is { Fulfilment: PartFulfilment.Present } && IsUncorroboratedHostMarkedWalkIn(part);
    }

    private void EmitEdgeEligibilities()
    {
        foreach (var edge in ComputeEligibleEdges())
            _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, edge.From, edge.To, edge.EdgeKind));
    }

    // #4385 — every edge the CURRENT present-parts state makes eligible, regardless of whether it was
    // already composed into the ledger. The one computation EmitEdgeEligibilities (at seal),
    // ReconcileLedgerEligibilities and PendingLedgerEdges (deferred settlement) all share, so the three
    // never drift into disagreeing about what "eligible" means.
    //
    // DEC-057/058 — a Present part whose subject is NOT platform-rooted (a tenant-local surrogate,
    // e.g. an unlinked walk-in) is excluded here, not upstream: presence assembly and the roster still
    // see it (Seal() proceeds, AttendanceMarked still republishes), but it raises and receives no
    // trust-edge eligibility, because there is no platform account behind it to move trust for.
    private static bool IsEligibleForTrustEdge(ParticipantPart p)
        => p.Fulfilment == PartFulfilment.Present && p.Subject is { IsPlatformRooted: true };

    private List<PendingLedgerEdge> ComputeEligibleEdges()
    {
        // #6366 — a walk-in only the host attested is asleep for the LEDGER as well as for reflections: the
        // host who marked them is the one the Host edge credits. Deferred, not dropped — once the walk-in
        // wakes, the edge surfaces here again and PendingLedgerEdges/ReconcileLedgerEligibilities settle it.
        var presentStudents = _parts.Where(p => p.Role == ActRole.Student && IsEligibleForTrustEdge(p) && !IsUncorroboratedHostMarkedWalkIn(p)).ToList();
        var teacher = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && IsEligibleForTrustEdge(p));
        var host = _parts.FirstOrDefault(p => p.Role == ActRole.Host && IsEligibleForTrustEdge(p));

        var edges = new List<PendingLedgerEdge>();
        if (host is null)
            return edges; // DEC-043 — no assembled presence key, no edge is eligible.

        foreach (var studentPart in presentStudents)
        {
            if (teacher is not null)
                edges.Add(new PendingLedgerEdge(studentPart.Subject!.Value, teacher.Subject!.Value, ActRole.Teacher));
            edges.Add(new PendingLedgerEdge(studentPart.Subject!.Value, host.Subject!.Value, ActRole.Host));
        }

        // Exactly one Teacher↔Host edge per occurrence regardless of N students (§5).
        if (teacher is not null)
            edges.Add(new PendingLedgerEdge(teacher.Subject!.Value, host.Subject!.Value, ActRole.Host));

        return edges;
    }

    // #4385 — occurrence-wide, unlike the self-scoped PendingReflectionEdgesFor: every edge the CURRENT
    // present-parts state makes eligible, minus every edge MarkLedgerEdgesComposed has already recorded
    // (from a participant-initiated seal/self-attest, or a prior ReconcileLedgerEligibilities call) —
    // appended or sanction-withheld, either way never retried. An edge the TIMEOUT seal path raised is
    // deliberately NOT composed (see MarkLedgerEdgesComposed), so it stays pending here until settled.
    // Empty once the presence key does not assemble (DEC-043): a class whose host never showed grants no
    // trust, deferred or otherwise.
    public IReadOnlyList<PendingLedgerEdge> PendingLedgerEdges(IPresenceProof proof)
    {
        if (proof.TryAssemble(this) is not PresenceProofResult.Assembled)
            return [];

        return ComputeEligibleEdges()
            .Where(edge => !_composedLedgerEdges.Any(c => c.From == edge.From && c.To == edge.To && c.EdgeKind == edge.EdgeKind))
            .ToList();
    }

    // #4385 — the deferred-settlement entry point: raises TrustEdgeEligibilityRaised for every edge
    // PendingLedgerEdges reports, with NO precipitating presence change of its own. Every other post-seal
    // raiser (SelfAttestAfterSeal, JoinBySelfAttest, CorroborateWalkInAfterSeal) only raises as the side
    // effect of resolving one participant's own part; a timeout-sealed class with a settled roster but no
    // visiting student has no such touch to ride on, which is exactly the gap this closes. Sealed-only —
    // an Open/Closing occurrence has nothing "deferred" yet, and Seal() itself is the first settlement.
    //
    // #8662 — raising an edge does NOT record it as composed: the caller marks it (MarkLedgerEdgesComposed)
    // only once TrustLedger.AppendActEntry has taken it, so an append that failed leaves the edge pending for
    // the next call. Calling this twice before anything is marked therefore raises the same edges twice.
    public IReadOnlyList<TrustEdgeEligibilityRaised> ReconcileLedgerEligibilities(IPresenceProof proof)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_not_sealed");

        var raised = PendingLedgerEdges(proof)
            .Select(edge => new TrustEdgeEligibilityRaised(Id, edge.From, edge.To, edge.EdgeKind))
            .ToList();

        foreach (var edge in raised)
            _domainEvents.Add(edge);

        return raised;
    }

    // #4385 — records that an edge has been offered to TrustLedger.AppendActEntry and taken (appended, or
    // sanction-withheld — either way, never retried: see PendingLedgerEdges). #8662 — called by the composing
    // layer AFTER the append, never in the same save as the seal or self-attest that raised the edge: an edge
    // marked before its append is lost for good when the append then fails (a process stop between the two
    // steps, an infrastructure exception, a domain refusal), because PendingLedgerEdges never offers a
    // composed edge again. Idempotent per edge (from, to, kind). The background TimeoutSealActOccurrenceHandler
    // never calls it — it has no sanctioned path to the ledger (inv 3) — so an edge it raised stays pending
    // until a later ReconcileLedgerEligibilities settles it.
    public void MarkLedgerEdgesComposed(IEnumerable<TrustEdgeEligibilityRaised> edges)
    {
        foreach (var edge in edges)
        {
            if (_composedLedgerEdges.Any(c => c.From == edge.From && c.To == edge.To && c.EdgeKind == edge.EdgeKind))
                continue;

            _composedLedgerEdges.Add(new ComposedTrustLedgerEdge(edge.From, edge.To, edge.EdgeKind));
        }
    }

    // #3089, owner ruling 2026-07-20 — an edge SLEEPS while both its ends rest on nothing but the word of
    // the people it would benefit.
    //
    // Self-attestation is what makes the closing form possible at all (#3088), and it is also what a pair
    // of colluding accounts can manufacture: schedule a class, both confirm themselves, harvest trust for a
    // room nobody entered. The ruling deliberately does NOT discount the magnitude of such an edge —
    // magnitudes are governed configuration (DEC-027/053), and an engineer inventing a discount is the
    // system quietly judging how honest people are. Instead the edge is simply not offered until ONE end is
    // corroborated: host-marked, or host-marked and self-confirmed. One outside witness is enough.
    //
    // This costs an honest pair nothing they would notice — a host who marks their roster corroborates
    // every student at once — and it removes the two-account farm entirely.
    private bool IsDormant(ParticipantPart signaller, ParticipantPart subject)
        => (signaller.Evidence == PresenceEvidence.SelfAttested && subject.Evidence == PresenceEvidence.SelfAttested)
           || IsUncorroboratedHostMarkedWalkIn(signaller)
           || IsUncorroboratedHostMarkedWalkIn(subject);

    // #3241 — a walk-in has no booking behind them, so a host who marks one is the SOLE source AND the
    // beneficiary: it rests on exactly the "word of the people it would benefit" that #3089 puts to sleep.
    // A booked student's host-mark is different — the booking is independent evidence they meant to be
    // there, which is why one host-mark corroborates a booked student but not a walk-in. So a host-marked
    // walk-in stays dormant until the walk-in themselves corroborates it (ConfirmOwnPresence → Corroborated),
    // which is the only thing that tells a real walk-in apart from one a host fabricated to farm trust.
    //
    // DEC-148 rule 2 — the second way out: the walk-in's own provider-settled payment for this class, together
    // with the conductor's Present mark standing when the occurrence sealed. Both halves, never one: payment
    // alone is intent, and the mark alone is the very word this rule distrusts. A sealed part is not edited
    // afterwards by the conductor except through the DEC-390 corrections, which refuse a part whose trust has moved, so a HostMarked
    // Present part on a Sealed occurrence IS the mark as it stood at the close or one added later in the window. Present is asked explicitly: HostMarked is also the evidence of a walk-in
    // the conductor ruled absent, and paying does not make an absence a presence.
    private bool IsUncorroboratedHostMarkedWalkIn(ParticipantPart part)
        => part.CommitKind == CommitKind.WalkIn
           && part.Evidence == PresenceEvidence.HostMarked
           && !IsWokenByOwnPayment(part);

    private bool IsWokenByOwnPayment(ParticipantPart part)
        => part.OwnPaymentSettledAt.HasValue
           && part.Fulfilment == PartFulfilment.Present
           && Status == OccurrenceStatus.Sealed;

    // Single source of truth for the reflection window: not Abandoned, and within ReflectionWindow of ExpectedEndAt.
    // #3089 — anchored on when the CLASS ENDED, not on when the act was settled.
    //
    // It used to require `Sealed`, and sealing requires EVERY part resolved — so one silent participant
    // held everyone else's trust hostage, and under the closing form (#3088) a person would have had to
    // come back a second time once the class settled. My trust toward the teacher does not depend on
    // whether some other student confirmed attendance.
    //
    // Anchoring on `ExpectedEndAt` also stops the window from stretching: the timeout path seals up to 24h
    // after opening, so a seal-anchored window meant the reflection inbox closed at an hour nobody could
    // predict from the class itself. Now it is 48h from the end of the class, always — long enough that an
    // evening class is still reachable two evenings later, which the old 24h-from-seal was not.
    //
    // Public so a reader outside the aggregate asks it instead of re-deriving the instant (#8664).
    public bool IsReflectionWindowOpen(DateTimeOffset now)
        => Status != OccurrenceStatus.Abandoned && now <= ExpectedEndAt + ReflectionWindow;

    // The same rule as IsReflectionWindowOpen, as a predicate a store can translate to SQL, so a repository's
    // pre-filter is this and not a second spelling of the window (#8664: the repository once anchored on
    // SealedAt and cut an early-sealed class's window by up to the class length). `now <= end + W` is
    // `end >= now - W`; the subtraction is done once here because an expression tree must not hold the
    // arithmetic on the column. ActOccurrenceTests pins the two forms to each other at the window's edges.
    public static Expression<Func<ActOccurrence, bool>> ReflectionWindowOpenAt(DateTimeOffset now)
    {
        var windowOpensAfter = now - ReflectionWindow;
        return o => o.Status != OccurrenceStatus.Abandoned && o.ExpectedEndAt >= windowOpensAfter;
    }

    /// <summary>
    /// DEC-147 — may <paramref name="actor"/> conduct this class. A surface asks this to OFFER a conduct key;
    /// the conduct methods themselves enforce it (<see cref="EnsureConductor"/>), so the answer is a
    /// courtesy, never the gate.
    /// </summary>
    /// <remarks>
    /// With no conductor named (no teacher with a platform account, or a row older than DEC-147) this answers
    /// true for anyone: who is a Host of the studio — of whom there may be several — is a fact about Identity
    /// roles that this aggregate cannot see, so the composing layer enforces it.
    /// </remarks>
    public bool IsConductor(TrustSubjectRef actor) => Conductor is not { } conductor || conductor == actor;

    // DEC-147 (#6362) — conduct belongs to the class's teacher at the start. A Host of the studio conducts beside them (#14053, owner
    // 2027-01-01); who is a Host is Identity's answer, so the caller says it. Enforced HERE rather than in each handler because a
    // predicate every handler must remember to ask is a predicate the next handler forgets (#3067).
    private void EnsureConductor(TrustSubjectRef actor, bool actingAsHost = false)
    {
        var studioHost = actingAsHost && TenantIdOrNull is not null;
        if (!studioHost && !IsConductor(actor))
            throw new InvalidOperationException("act.not_conductor");
    }

    // DEC-147 — a teacher who conducts may not rule on the HOST's part, either way: marking the host present
    // would hand the host Space edges on the teacher's word, and marking them absent would be the teacher's
    // word against the person who runs the studio. The host speaks for their own part (ConfirmOwnPresence
    // before seal, SelfAttestAfterSeal after it); only a host conducting their own class rules on it.
    private void EnsureMayRuleOnHost(TrustSubjectRef actor)
    {
        if (Conductor is { } conductor && HostPart?.Subject != conductor && actor == conductor)
            throw new InvalidOperationException("act.host_part_not_rulable_by_teacher");
    }

    private ParticipantPart? HostPart => _parts.FirstOrDefault(p => p.Role == ActRole.Host);

    // Note what this does NOT reject: `Closing`. A class being over is exactly when the roster is still
    // being reconciled — refusing presence there would make the closing form impossible (#3087).
    private void EnsureOpen()
    {
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        EnsureNotAbandoned();
    }

    // INV-ACT-012 — the one way a part joins the roster after Open. OwnPartOf and HostResolvePresence read the FIRST part
    // of a subject, so a second one would be invisible to every ruling; callers decide whether a repeat is idempotent
    // before they get here, and this refuses whatever slips past them.
    private void LayPart(ParticipantPart part)
    {
        if (part.Subject is { } subject)
        {
            EnsureSubjectNotInDifferentRole(subject, part.Role);
            if (_parts.Any(p => p.Subject == subject))
                throw new InvalidOperationException("act.part_already_exists");
        }

        _parts.Add(part);
    }

    private void EnsureSubjectNotInDifferentRole(TrustSubjectRef subject, ActRole intendedRole)
    {
        var existing = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == subject);
        if (existing is not null && existing.Role != intendedRole)
            throw new InvalidOperationException("act.subject_already_holds_role");
    }

    // Host and Teacher may only have one present part each.
    // #3098 — refuses a DIFFERENT occupant, not any occupant.
    //
    // Single-occupancy means "one teacher", never "this teacher cannot be recorded twice". Without the
    // subject this guard could not tell those apart, so it answered the second question while claiming the
    // first — and the sibling path had already disagreed with it for years: RecordStudentPresent is
    // idempotent per subject, RecordTeacherPresent threw. Nothing could reach the disagreement until
    // self-attestation (#3088) made a Present teacher part exist before check-in, at which point it became
    // a broken button rather than a curiosity.
    private void EnsureSingleOccupantRoleNotTaken(ActRole role, TrustSubjectRef subject)
    {
        if (_parts.Any(p => p.Role == role && p.Fulfilment == PartFulfilment.Present && p.Subject != subject))
            throw new InvalidOperationException("act.role_already_taken");
    }
}
