using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// Aggregate root for a single physical gathering and all its role-signatures (DEC-039).
// One occurrence per ScheduleSlot; consistency boundary for presence-key assembly and
// the role-in-act independence invariant (EDGE-001). ITenantOwned — the act physically
// happens inside a studio and is income-relevant to the Host (DEC-039).
public sealed class ActOccurrence : ITenantOwned, IHasDomainEvents
{
    // Reflection stays meaningful only while the act is fresh; after this window the inbox
    // closes and no new signal may be issued (T3b).
    public static readonly TimeSpan ReflectionWindow = TimeSpan.FromHours(24);

    private readonly List<object> _domainEvents = [];
    private readonly List<ParticipantPart> _parts = [];
    private readonly List<IssuedTrustSignal> _issuedSignals = [];

    public ActOccurrenceId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public SlotId SlotId { get; private set; }
    // Denormalized from Scheduling.ScheduleSlot.Discipline at Open() (#2093) — mirrors the SlotId
    // correlation pattern: a plain taxonomy slug, never a cross-module type reference. Feeds
    // GetDisciplinePracticeDistributionQuery for the aura's per-discipline weighting; null when the
    // slot had no discipline set.
    public string? Discipline { get; private set; }
    public OccurrenceStatus Status { get; private set; } = OccurrenceStatus.Open;
    // DEC-059 — OccurrenceTimeoutService's 24h grace window is measured from here (an approximation of
    // "slot end-time + 24h" that keeps the timeout self-contained within Attendance; Attendance never
    // references Scheduling's slot-end timestamp directly).
    public DateTimeOffset OpenedAt { get; private set; }
    public DateTimeOffset? SealedAt { get; private set; }

    public IReadOnlyList<ParticipantPart> Parts => _parts.AsReadOnly();
    public IReadOnlyList<IssuedTrustSignal> IssuedSignals => _issuedSignals.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private ActOccurrence() { }

    private ActOccurrence(ActOccurrenceId id, TenantId tenantId, SlotId slotId, string? discipline)
    {
        Id = id;
        TenantId = tenantId;
        SlotId = slotId;
        Discipline = discipline;
        OpenedAt = DateTimeOffset.UtcNow;
    }

    // Materialise an occurrence from the pre-signed contract; Host part is laid immediately.
    // discipline denormalizes ScheduleSlot.Discipline at open time (#2093) — the caller (Web
    // composition root) resolves it from Scheduling; Attendance never references Scheduling types.
    public static ActOccurrence Open(TenantId tenantId, SlotId slotId, TrustSubjectRef hostSubject, string? discipline = null)
    {
        var occurrence = new ActOccurrence(ActOccurrenceId.New(), tenantId, slotId, discipline);
        occurrence._parts.Add(ParticipantPart.Create(
            ParticipantPartId.New(), ActRole.Host, hostSubject, CommitKind.HostAnchor, hostSubject));
        occurrence._domainEvents.Add(new ActOccurrenceOpened(occurrence.Id, slotId, tenantId, DateTimeOffset.UtcNow));
        return occurrence;
    }

    // Teacher is a single-occupant role; repeated call for a different subject is rejected. A Pending
    // teacher placeholder (roster pre-population, #2278) is converted in place rather than duplicated —
    // EnsureSingleOccupantRoleNotTaken only counts Present parts, so a stale Pending part would
    // otherwise survive check-in and still block Seal()'s pending-part guard.
    public void RecordTeacherPresent(TrustSubjectRef teacher, TrustSubjectRef recordedBy)
    {
        EnsureOpen();
        EnsureSubjectNotInDifferentRole(teacher, ActRole.Teacher);

        var pending = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.Pending);
        if (pending is not null)
        {
            pending.MarkPresent(teacher, CommitKind.Booked, recordedBy);
        }
        else
        {
            EnsureSingleOccupantRoleNotTaken(ActRole.Teacher);
            _parts.Add(ParticipantPart.Create(ParticipantPartId.New(), ActRole.Teacher, teacher, CommitKind.Booked, recordedBy));
        }

        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Teacher, teacher, CommitKind.Booked, DateTimeOffset.UtcNow));
    }

    // N students per group class; CommitKind = Booked or WalkIn. Idempotent per subject. A Pending
    // student placeholder for this exact subject (#2278) is converted in place, same reasoning as
    // RecordTeacherPresent above.
    public void RecordStudentPresent(TrustSubjectRef student, TrustSubjectRef recordedBy, CommitKind commitKind)
    {
        EnsureOpen();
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

        _parts.Add(ParticipantPart.Create(ParticipantPartId.New(), ActRole.Student, student, commitKind, recordedBy));
        _domainEvents.Add(new ParticipantMarkedPresent(Id, ActRole.Student, student, commitKind, DateTimeOffset.UtcNow));
    }

    // Contract non-fulfilment fact — a missing part is not a mystery failure (blueprint §2). A matching
    // Pending placeholder (#2278) is converted in place rather than duplicated, same reasoning as
    // RecordTeacherPresent above; RecordPartNotFulfilledCommand's own no-show window gate (attendance
    // window policy) already ensures this is only called once class start has passed.
    public void RecordPartNotFulfilled(ActRole role, TrustSubjectRef? subject = null)
    {
        EnsureOpen();

        var pending = _parts.FirstOrDefault(p => p.Role == role && p.Fulfilment == PartFulfilment.Pending
            && (subject is null ? p.Subject is null : p.Subject == subject));
        if (pending is not null)
            pending.MarkNotFulfilled();
        else
            _parts.Add(ParticipantPart.CreateNotFulfilled(ParticipantPartId.New(), role, subject));

        _domainEvents.Add(new PartNotFulfilled(Id, role, subject, DateTimeOffset.UtcNow));
    }

    // DEC-059 — pre-populates an expected role before the participant checks in (roster
    // pre-population — Open()/RecordTeacherPresent/RecordStudentPresent don't call this yet; that
    // wiring is #2278's job). Gives Seal()'s pending-part guard and the timeout path something real.
    public void ExpectPart(ActRole role, TrustSubjectRef? subject = null)
    {
        EnsureOpen();
        _parts.Add(ParticipantPart.CreatePending(ParticipantPartId.New(), role, subject));
    }

    // DEC-059 timeout path — converts every still-Pending part to NotFulfilled (a recorded fact, never
    // a trust evaluation — invariant 3) so an occurrence never blocks sealing indefinitely on a host who
    // never confirmed. Emits the same PartNotFulfilled fact a host-initiated non-fulfilment would.
    public void ResolvePendingPartsAsNotFulfilled()
    {
        EnsureOpen();
        foreach (var pending in _parts.Where(p => p.Fulfilment == PartFulfilment.Pending).ToList())
        {
            pending.MarkNotFulfilled();
            _domainEvents.Add(new PartNotFulfilled(Id, pending.Role, pending.Subject, DateTimeOffset.UtcNow));
        }
    }

    // Seals the occurrence. Runs IPresenceProof, then emits OccurrenceSealed +
    // per-edge eligibilities + republishes AttendanceMarked (DEC-040 backward compat).
    public void Seal(IPresenceProof proof)
    {
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");

        // DEC-059 — every part must be resolved (Present or NotFulfilled) before sealing; a still-
        // Pending part means the roster hasn't been reconciled yet. TimeoutSealActOccurrenceCommand
        // calls ResolvePendingPartsAsNotFulfilled first specifically to satisfy this.
        if (_parts.Any(p => p.Fulfilment == PartFulfilment.Pending))
            throw new InvalidOperationException("act.cannot_seal_with_pending_parts");

        var result = proof.TryAssemble(this);
        var assembled = result is PresenceProofResult.Assembled;

        Status = OccurrenceStatus.Sealed;
        SealedAt = DateTimeOffset.UtcNow;

        _domainEvents.Add(new OccurrenceSealed(Id, SlotId, TenantId, assembled, SealedAt.Value));

        // DEC-040: republish AttendanceMarked so Memberships/Gamification consumers are unaffected.
        foreach (var studentPart in _parts.Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present))
            _domainEvents.Add(new AttendanceMarked(TenantId, new AttendanceId(studentPart.Id.Value), new BookingId(Id.Value), SealedAt.Value, AttendanceStatus.Present));

        if (assembled)
            EmitEdgeEligibilities();
    }

    // Optional per-participant, per-edge signal → drives M6 AppendActEntry via TrustSignalIssued (DEC-044).
    // Persists the issued edge for dedup + the reflection inbox, and is only accepted inside the 24h window.
    public void IssueTrustSignal(TrustSubjectRef signaller, TrustSubjectRef subject, ActRole edgeKind, TrustSentiment sentiment, DateTimeOffset now)
    {
        if (Status != OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.presence_key_not_assembled");

        if (!IsReflectionWindowOpen(now))
            throw new InvalidOperationException("act.reflection_window_closed");

        var signallerPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == signaller && p.Fulfilment == PartFulfilment.Present);
        if (signallerPart is null)
            throw new InvalidOperationException("act.signaller_not_participant");

        var subjectPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == subject && p.Fulfilment == PartFulfilment.Present);
        if (subjectPart is null)
            throw new InvalidOperationException("act.subject_not_participant");

        // Hard anti-gaming invariant (DEC-042).
        if (signallerPart.Role == ActRole.Student && subjectPart.Role == ActRole.Student)
            throw new InvalidOperationException("act.student_student_edge_forbidden");

        // Nature-match: edgeKind must match the subject's role (Teacher → knowledge; Host → space).
        if (subjectPart.Role != edgeKind)
            throw new InvalidOperationException("act.edge_nature_mismatch");

        // One signal per (signaller, subject, edge) — reflection is a single judgement, not a tally.
        if (_issuedSignals.Any(s => s.Signaller == signaller && s.Subject == subject && s.EdgeKind == edgeKind))
            throw new InvalidOperationException("act.trust_signal_already_issued");

        _issuedSignals.Add(new IssuedTrustSignal(signaller, subject, edgeKind, sentiment, now));
        _domainEvents.Add(new TrustSignalIssued(Id.Value, signaller, subject, edgeKind, sentiment, now));
    }

    // Self-only reflection-inbox projection: the edges this participant may still appraise here —
    // sealed, inside the 24h window, self present, co-participant present, never student↔student
    // (DEC-042), and not already signalled. Empty when nothing is pending.
    public IReadOnlyList<ReflectionEdge> PendingReflectionEdgesFor(TrustSubjectRef self, DateTimeOffset now)
    {
        if (!IsReflectionWindowOpen(now))
            return [];

        var selfPart = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == self && p.Fulfilment == PartFulfilment.Present);
        if (selfPart is null)
            return [];

        var edges = new List<ReflectionEdge>();
        foreach (var part in _parts)
        {
            if (!part.Subject.HasValue || part.Fulfilment != PartFulfilment.Present || part.Subject.Value == self)
                continue;
            if (selfPart.Role == ActRole.Student && part.Role == ActRole.Student)
                continue;
            if (_issuedSignals.Any(s => s.Signaller == self && s.Subject == part.Subject.Value && s.EdgeKind == part.Role))
                continue;
            edges.Add(new ReflectionEdge(part.Subject.Value, part.Role));
        }

        return edges;
    }

    private void EmitEdgeEligibilities()
    {
        var presentStudents = _parts.Where(p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue).ToList();
        var teacher = _parts.FirstOrDefault(p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue);
        var host = _parts.First(p => p.Role == ActRole.Host && p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue);

        foreach (var studentPart in presentStudents)
        {
            if (teacher is not null)
                _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, studentPart.Subject!.Value, teacher.Subject!.Value, ActRole.Teacher));
            _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, studentPart.Subject!.Value, host.Subject!.Value, ActRole.Host));
        }

        // Exactly one Teacher↔Host edge per occurrence regardless of N students (§5).
        if (teacher is not null)
            _domainEvents.Add(new TrustEdgeEligibilityRaised(Id, teacher.Subject!.Value, host.Subject!.Value, ActRole.Host));
    }

    // Single source of truth for the reflection window: sealed and within ReflectionWindow of SealedAt.
    private bool IsReflectionWindowOpen(DateTimeOffset now)
        => Status == OccurrenceStatus.Sealed && SealedAt is not null && now <= SealedAt.Value + ReflectionWindow;

    private void EnsureOpen()
    {
        if (Status == OccurrenceStatus.Sealed)
            throw new InvalidOperationException("act.occurrence_already_sealed");
    }

    private void EnsureSubjectNotInDifferentRole(TrustSubjectRef subject, ActRole intendedRole)
    {
        var existing = _parts.FirstOrDefault(p => p.Subject.HasValue && p.Subject.Value == subject);
        if (existing is not null && existing.Role != intendedRole)
            throw new InvalidOperationException("act.subject_already_holds_role");
    }

    // Host and Teacher may only have one present part each.
    private void EnsureSingleOccupantRoleNotTaken(ActRole role)
    {
        if (_parts.Any(p => p.Role == role && p.Fulfilment == PartFulfilment.Present))
            throw new InvalidOperationException("act.role_already_taken");
    }
}
