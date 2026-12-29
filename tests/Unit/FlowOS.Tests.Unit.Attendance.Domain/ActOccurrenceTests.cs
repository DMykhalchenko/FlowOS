using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

public sealed class ActOccurrenceTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    // DEC-147 — the conduct methods take the acting person; with no conductor named, the host conducts.
    private static TrustSubjectRef HostOf(ActOccurrence occurrence) => occurrence.Parts.First(p => p.Role == ActRole.Host).Subject!.Value;
    private static TenantId ATenant() => TenantId.New();
    private static SlotId ASlot() => SlotId.New();

    [Fact]
    public void Open_LaysHostPartAndEmitsOpened()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);

        Assert.Equal(OccurrenceStatus.Open, occ.Status);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>());
    }

    // #2093 — denormalized from Scheduling.ScheduleSlot.Discipline, feeds the per-discipline aura weight.
    // #3155 — the two non-fulfilment paths must record DISTINCT provenance, because only a Timeout one may
    // later be self-attested back to Present. Before this both went through MarkNotFulfilled with
    // RecordedBy=default and were indistinguishable.
    [Fact]
    public void Timeout_NonFulfilment_HasTimeoutProvenance()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.ResolvePendingPartsAsNotFulfilled();

        var part = occ.Parts.Single(p => p.Role == ActRole.Student);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Equal(NonFulfilmentSource.Timeout, part.NonFulfilmentSource);
    }

    [Fact]
    public void HostRosterNoShow_HasHostProvenance_NotTimeout()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, student);

        var part = occ.Parts.Single(p => p.Role == ActRole.Student);
        Assert.Equal(NonFulfilmentSource.Host, part.NonFulfilmentSource);
    }

    // #3142 — the clock-opened path. Its whole reason to exist is that the Host part is PENDING, not
    // Present: an occurrence no one touched holds no proof the host was there, so it must not seed host
    // trust. The manual Open() below is the control — it lays the SAME host Present, so this pair proves
    // the two paths genuinely differ rather than the assertion passing for any host part.
    [Fact]
    public void OpenOnSchedule_LaysHostPartPending_NotPresent()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);

        var hostPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Equal(PartFulfilment.Pending, hostPart.Fulfilment);
        Assert.Equal(OccurrenceStatus.Open, occ.Status);
        Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>());
    }

    [Fact]
    public void Open_Manual_LaysHostPartPresent_TheControl()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // A Pending host carries NO presence evidence (ParticipantPart.Evidence), so nothing about an
    // auto-opened, unconfirmed host can seed a trust edge — the anti-abuse rule stated as data.
    [Fact]
    public void OpenOnSchedule_HostPart_HasNoPresenceEvidence()
    {
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        Assert.Equal(PresenceEvidence.None, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Evidence);
    }

    // The host is still the host anchor — only its fulfilment differs from the manual path, not its
    // commit kind — so when it is later confirmed it reads exactly as a host, not a booked attendee.
    [Fact]
    public void OpenOnSchedule_HostPart_KeepsHostAnchorCommitKind()
    {
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        Assert.Equal(CommitKind.HostAnchor, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).CommitKind);
    }

    [Fact]
    public void OpenOnSchedule_StoresExpectedEndAtAndDiscipline()
    {
        var end = DateTimeOffset.UtcNow.AddHours(1);
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), ASubject(), end, "Vinyasa");

        Assert.Equal(end, occ.ExpectedEndAt);
        Assert.Equal("Vinyasa", occ.Discipline);
    }

    [Fact]
    public void Open_WithDiscipline_StoresIt()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow, "Ashtanga Mysore");

        Assert.Equal("Ashtanga Mysore", occ.Discipline);
    }

    [Fact]
    public void Open_WithoutDiscipline_IsNull()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        Assert.Null(occ.Discipline);
    }

    // OpenedAt is stamped at open time and survives as an AUDIT field. The timeout grace is no longer
    // measured from it — that moved to ExpectedEndAt in #3143 (DEC-059 stated literally) — but the stamp
    // itself is still recorded.
    [Fact]
    public void Open_SetsOpenedAt_ToNow()
    {
        var before = DateTimeOffset.UtcNow;
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var after = DateTimeOffset.UtcNow;

        Assert.InRange(occ.OpenedAt, before, after);
    }

    [Fact]
    public void RecordTeacherPresent_AddsPartAndEmitsEvent()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var teacher = ASubject();

        occ.RecordTeacherPresent(teacher, ASubject());

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Subject == teacher);
        Assert.Single(occ.DomainEvents.OfType<ParticipantMarkedPresent>(), e => e.Role == ActRole.Teacher);
    }

    [Fact]
    public void RecordStudentPresent_IsIdempotentPerSubject()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();

        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);
        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student);
    }

    // #3241 — a walk-in the host added by mistake is hard-removed pre-seal: the part is gone and a
    // WalkInPartRemoved event records who removed it.
    [Fact]
    public void RemoveWalkInPart_RemovesTheWalkInPart_AndRaisesEvent()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        var host = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        occ.RemoveWalkInPart(walkIn, host);

        Assert.DoesNotContain(occ.Parts, p => p.Role == ActRole.Student && p.Subject == walkIn);
        var ev = Assert.Single(occ.DomainEvents.OfType<WalkInPartRemoved>());
        Assert.Equal(walkIn, ev.Subject);
        Assert.Equal(host, ev.RemovedBy);
    }

    // #3241 — only a WALK-IN part is removable this way. A Booked part is a real prior fact (a booking): it is
    // retracted via HostResolvePresence → NotFulfilled, never hard-deleted.
    [Fact]
    public void RemoveWalkInPart_OnABookedPart_IsRefused()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var booked = ASubject();
        occ.RecordStudentPresent(booked, ASubject(), CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(booked, ASubject()));
        Assert.Equal("act.only_walk_in_removable", ex.Message);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == booked);
    }

    // #3932 — the "or self-attested" half of RemoveWalkInPart's own comment, which its guard did not
    // enforce until now. ConfirmOwnPresence stamps SelfAttestedAt and leaves CommitKind at WalkIn, so the
    // CommitKind test alone let a host hard-delete the one part they must not: corroboration is what wakes
    // the dormant trust edge (#3254/#3089), so removing it destroys the person's own word about a class
    // they demonstrably attended. Unreachable — and therefore green — until #3932 gave walk-ins a way to
    // exist at all.
    //
    // Control: RemoveWalkInPart_RemovesTheWalkInPart_AndRaisesEvent above removes the SAME shape of part
    // without the attestation, so this cannot pass by removal being broken generally.
    [Fact]
    public void RemoveWalkInPart_OnAWalkInWhoHasSelfAttested_IsRefused()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        var host = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.ConfirmOwnPresence(walkIn, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(walkIn, host));
        Assert.Equal("act.corroborated_walk_in_not_removable", ex.Message);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == walkIn);
        Assert.Empty(occ.DomainEvents.OfType<WalkInPartRemoved>());
    }

    [Fact]
    public void RemoveWalkInPart_ForASubjectWithNoPart_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(ASubject(), ASubject()));
        Assert.Equal("act.no_expected_part_for_subject", ex.Message);
    }

    // #3241 — a roster edit is refused once the occurrence has left the Open/Closing window (EnsureOpen).
    [Fact]
    public void RemoveWalkInPart_WhenAbandoned_IsRefused()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, ASubject(), CommitKind.WalkIn);
        occ.Abandon("slot_cancelled", DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(walkIn, ASubject()));
        Assert.Equal("act.occurrence_abandoned", ex.Message);
    }

    [Fact]
    public void RecordTeacherPresent_WhenRoleAlreadyTaken_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordTeacherPresent(ASubject(), ASubject()));
        Assert.Equal("act.role_already_taken", ex.Message);
    }

    [Fact]
    public void RecordStudentPresent_WhenSubjectAlreadyHoldsTeacherRole_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var subject = ASubject();
        occ.RecordTeacherPresent(subject, ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordStudentPresent(subject, ASubject(), CommitKind.Booked));
        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void RecordPartNotFulfilled_AddsNotFulfilledPart()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Teacher);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.NotFulfilled);
        Assert.Single(occ.DomainEvents.OfType<PartNotFulfilled>());
    }

    // #2278 — roster confirm: a Pending student part (pre-populated via ExpectPart) must be CONVERTED to
    // Present, never left behind as a duplicate/orphan that would still block Seal()'s pending-part guard.
    [Fact]
    public void RecordStudentPresent_WithMatchingPendingPart_ConvertsItInPlace()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student);
        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Role == ActRole.Student).Fulfilment);
        Assert.Single(occ.DomainEvents.OfType<ParticipantMarkedPresent>(), e => e.Role == ActRole.Student);
    }

    [Fact]
    public void RecordTeacherPresent_WithPendingTeacherPart_ConvertsItInPlace()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var expectedTeacher = ASubject();
        occ.ExpectPart(ActRole.Teacher, expectedTeacher);

        // A substitute teacher checks in against the same Pending slot — the placeholder converts to
        // whoever actually showed up, it isn't tied to the originally expected subject.
        var actualTeacher = ASubject();
        occ.RecordTeacherPresent(actualTeacher, ASubject());

        var teacherPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
        Assert.Equal(PartFulfilment.Present, teacherPart.Fulfilment);
        Assert.Equal(actualTeacher, teacherPart.Subject);
    }

    [Fact]
    public void RecordPartNotFulfilled_WithMatchingPendingPart_ConvertsItInPlace()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, student);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student);
        Assert.Equal(PartFulfilment.NotFulfilled, occ.Parts.Single(p => p.Role == ActRole.Student).Fulfilment);
    }

    // The Pending→Present conversion must not resurrect Seal()'s pending-part guard — this is the whole
    // point of converting in place instead of adding a duplicate part.
    [Fact]
    public void RecordStudentPresent_ThenSeal_WithNoOtherPendingParts_Succeeds()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);
        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);

        occ.SealOnTimeout(new NeverAssembledStub());

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    [Fact]
    public void Seal_WhenAssembled_EmitsSealedEventAndEdgeEligibilities()
    {
        var (tenant, slot) = (ATenant(), ASlot());
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();

        var occ = ActOccurrence.Open(tenant, slot, host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        occ.SealOnTimeout(AlwaysAssembled);

        var sealed_ = Assert.Single(occ.DomainEvents.OfType<OccurrenceSealed>());
        Assert.True(sealed_.PresenceKeyAssembled);

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // student→teacher (knowledge) + student→host (space) + teacher→host (space) = 3
        Assert.Equal(3, edges.Count);
    }

    [Fact]
    public void Seal_WhenNotAssembled_SealedEventHasFalseFlag()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        occ.SealOnTimeout(NeverAssembled);

        var sealed_ = Assert.Single(occ.DomainEvents.OfType<OccurrenceSealed>());
        Assert.False(sealed_.PresenceKeyAssembled);
        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void Seal_GroupClass_EmitsCorrectEdgeCountForMultipleStudents()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);

        var students = Enumerable.Range(0, 4).Select(_ => ASubject()).ToList();
        foreach (var s in students) occ.RecordStudentPresent(s, host, CommitKind.Booked);

        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // 4 × (student→teacher + student→host) + 1 × (teacher→host) = 9
        Assert.Equal(9, edges.Count);
    }

    [Fact]
    public void Seal_AlreadySealed_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SealOnTimeout(AlwaysAssembled));
        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    // ── DEC-059 — pending-part guard + timeout resolution ─────────────────

    [Fact]
    public void ExpectPart_AddsAPendingPart()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();

        occ.ExpectPart(ActRole.Student, student);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student && p.Fulfilment == PartFulfilment.Pending);
    }

    [Fact]
    public void Seal_WithPendingPart_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SealOnTimeout(AlwaysAssembled));
        Assert.Equal("act.cannot_seal_with_pending_parts", ex.Message);
    }

    [Fact]
    public void ResolvePendingPartsAsNotFulfilled_ConvertsPendingToNotFulfilled_AndEmitsFact()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.ResolvePendingPartsAsNotFulfilled();

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student && p.Fulfilment == PartFulfilment.NotFulfilled);
        Assert.DoesNotContain(occ.Parts, p => p.Fulfilment == PartFulfilment.Pending);
        Assert.Single(occ.DomainEvents.OfType<PartNotFulfilled>());
    }

    [Fact]
    public void ResolvePendingPartsAsNotFulfilled_ThenSeal_Succeeds()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());

        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(NeverAssembled);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    // Invariant 3 (DEC-059) — a timeout-resolved NotFulfilled part must never raise trust-edge
    // eligibility; only Present parts do.
    [Fact]
    public void ResolvePendingPartsAsNotFulfilled_ThenSeal_RaisesNoEligibilityForResolvedParts()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.ExpectPart(ActRole.Student, ASubject());   // never checked in

        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(AlwaysAssembled);

        // Only the teacher→host edge — the never-checked-in student raises nothing.
        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.Single(edges);
        Assert.Equal(teacher, edges[0].From);
        Assert.Equal(host, edges[0].To);
    }

    [Fact]
    public void ExpectPart_OnSealedOccurrence_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.SealOnTimeout(NeverAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.ExpectPart(ActRole.Student));
        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_WhenNotSealed_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(ASubject(), ASubject(), ActRole.Teacher, TrustSentiment.Strengthened, DateTimeOffset.UtcNow));
        Assert.Equal("act.occurrence_not_sealed", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_StudentToStudent_Throws()
    {
        var host = ASubject();
        var student1 = ASubject();
        var student2 = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(student1, host, CommitKind.Booked);
        occ.RecordStudentPresent(student2, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(student1, student2, ActRole.Student, TrustSentiment.Strengthened, occ.SealedAt!.Value));
        Assert.Equal("act.student_student_edge_forbidden", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_SignallerNotInOccurrence_Throws()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(ASubject(), host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(ASubject(), host, ActRole.Host, TrustSentiment.Strengthened, occ.SealedAt!.Value));
        Assert.Equal("act.signaller_not_participant", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_SubjectNotInOccurrence_ThrowsSubjectKey()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        // Signaller (student) IS present; subject (an absent teacher) is not — the error must point at the subject.
        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(student, ASubject(), ActRole.Teacher, TrustSentiment.Strengthened, occ.SealedAt!.Value));
        Assert.Equal("act.subject_not_participant", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_EdgeKindMismatch_Throws()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        // Student signals towards teacher but claims edgeKind = Host (mismatch)
        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(student, teacher, ActRole.Host, TrustSentiment.Strengthened, occ.SealedAt!.Value));
        Assert.Equal("act.edge_nature_mismatch", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_StudentToTeacher_EmitsTrustSignalIssued()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Weakened, occ.SealedAt!.Value);

        var signal = Assert.Single(occ.DomainEvents.OfType<TrustSignalIssued>());
        Assert.Equal(student, signal.Signaller);
        Assert.Equal(teacher, signal.Subject);
        Assert.Equal(ActRole.Teacher, signal.EdgeKind);
        Assert.Equal(TrustSentiment.Weakened, signal.Sentiment);
        Assert.Equal(occ.Id.Value, signal.OccurrenceCorrelationId);

        var persisted = Assert.Single(occ.IssuedSignals);
        Assert.Equal(student, persisted.Signaller);
        Assert.Equal(teacher, persisted.Subject);
        Assert.Equal(ActRole.Teacher, persisted.EdgeKind);
        Assert.Equal(TrustSentiment.Weakened, persisted.Sentiment);
    }

    [Fact]
    public void IssueTrustSignal_SameEdgeTwice_Throws()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);
        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, occ.SealedAt!.Value);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Weakened, occ.SealedAt!.Value));
        Assert.Equal("act.trust_signal_already_issued", ex.Message);
        Assert.Single(occ.IssuedSignals);
    }

    // #13699 — the answer ends the question for the person who gave it, and says nothing about anybody.
    [Fact]
    public void FinishReflection_EndsTheQuestionForThatPersonOnly_WithNoSignal()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var now = new DateTimeOffset(2026, 1, 15, 9, 0, 0, TimeSpan.Zero);
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, now);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);
        Assert.Equal(2, occ.PendingReflectionEdgesFor(student, now).Count);

        occ.FinishReflection(student, now);
        occ.FinishReflection(student, now + TimeSpan.FromHours(1));

        Assert.Empty(occ.PendingReflectionEdgesFor(student, now));
        Assert.NotEmpty(occ.PendingReflectionEdgesFor(teacher, now));
        Assert.Empty(occ.IssuedSignals);
        Assert.Equal(now, Assert.Single(occ.FinishedReflections).FinishedAtUtc);
    }

    [Fact]
    public void FinishReflection_ByATimedOutParticipant_ClosesTheirDoor()
    {
        var occ = SealedWithTimedOutStudent(out _, out var timedOut);
        var now = occ.SealedAt!.Value;
        Assert.True(occ.IsSelfAttestableBy(timedOut, now));

        occ.FinishReflection(timedOut, now);

        Assert.False(occ.IsSelfAttestableBy(timedOut, now));
    }

    [Fact]
    public void FinishReflection_BeforeTheSealOrAfterTheWindow_Throws()
    {
        var open = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), new DateTimeOffset(2026, 1, 15, 9, 0, 0, TimeSpan.Zero));
        Assert.Equal("act.occurrence_not_sealed",
            Assert.Throws<InvalidOperationException>(() => open.FinishReflection(ASubject(), open.ExpectedEndAt)).Message);

        var occ = SealedWithTimedOutStudent(out _, out var timedOut);
        var afterWindow = occ.ExpectedEndAt + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);
        Assert.Equal("act.reflection_window_closed",
            Assert.Throws<InvalidOperationException>(() => occ.FinishReflection(timedOut, afterWindow)).Message);
    }

    [Fact]
    public void IssueTrustSignal_AfterReflectionWindow_Throws()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var afterWindow = occ.SealedAt!.Value + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, afterWindow));
        Assert.Equal("act.reflection_window_closed", ex.Message);
    }

    [Fact]
    public void PendingReflectionEdgesFor_PresentStudent_ReturnsTeacherAndHostEdges()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.PendingReflectionEdgesFor(student, occ.SealedAt!.Value);

        Assert.Equal(2, edges.Count);
        Assert.Contains(edges, e => e.Subject == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(edges, e => e.Subject == host && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void PendingReflectionEdgesFor_ExcludesAlreadySignalledEdge()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);
        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Strengthened, occ.SealedAt!.Value);

        var edges = occ.PendingReflectionEdgesFor(student, occ.SealedAt!.Value);

        Assert.Equal(ActRole.Host, Assert.Single(edges).EdgeKind);
    }

    [Fact]
    public void PendingReflectionEdgesFor_NeverYieldsStudentToStudentEdge()
    {
        var (host, student1, student2) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(student1, host, CommitKind.Booked);
        occ.RecordStudentPresent(student2, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.PendingReflectionEdgesFor(student1, occ.SealedAt!.Value);

        Assert.Equal(ActRole.Host, Assert.Single(edges).EdgeKind);
    }

    [Fact]
    public void PendingReflectionEdgesFor_AfterWindow_ReturnsEmpty()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.PendingReflectionEdgesFor(student, occ.SealedAt!.Value + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1));

        Assert.Empty(edges);
    }

    [Fact]
    public void PendingReflectionEdgesFor_WhenSelfNotPresent_ReturnsEmpty()
    {
        var (host, teacher, student) = (ASubject(), ASubject(), ASubject());
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.PendingReflectionEdgesFor(ASubject(), occ.SealedAt!.Value);

        Assert.Empty(edges);
    }

    [Fact]
    public void RecordPartNotFulfilled_OnSealedOccurrence_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Teacher));
        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    // ── #3088 — the participant's own word, with the host as arbiter ─────────────────────────────────
    //
    // Until now ONLY the host could resolve a part, so a host who never opened the roster left every part
    // Pending, Seal() refused, and the whole trust chain behind it died — silently, on a screen nobody was
    // looking at. These pin the way out of that, and the guards that keep it honest.

    // #8237 — the class the CLOCK opened lays the host's part Pending. The host answers for it with their own word, and then — nothing else Pending — the class seals. Before the roster
    // offered that answer, this was the one state no one could leave: «Не всі учасники підтверджені» for every role.
    [Fact]
    public void AnOccurrenceOpenedByTheClock_Seals_OnceTheHostConfirmsTheirOwnPart()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);

        var refused = Assert.Throws<InvalidOperationException>(() => occ.Seal(host, AlwaysAssembled));
        Assert.Equal("act.cannot_seal_with_pending_parts", refused.Message);

        occ.ConfirmOwnPresence(host, DateTimeOffset.UtcNow);
        occ.Seal(host, AlwaysAssembled);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    // #8237 / trust — the host's OWN answer must move trust exactly as an occurrence the host opened by hand would: the edges depend on who is Present and platform-rooted, never on whether
    // the host's presence was anchored at the opening or attested afterwards. A clock-opened class whose host confirms themselves, with a teacher and a student marked, raises all three edges.
    [Fact]
    public void AClockOpenedClass_WhoseHostConfirmsThemselves_RaisesTheSameEdgesAsAHandOpenedOne()
    {
        static List<(TrustSubjectRef From, TrustSubjectRef To, ActRole Kind)> Edges(ActOccurrence occ) =>
            [.. occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().Select(e => (e.From, e.To, e.EdgeKind))];

        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();

        var byHand = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        byHand.RecordTeacherPresent(teacher, host);
        byHand.RecordStudentPresent(student, host, CommitKind.Booked);
        byHand.Seal(host, Mutual);

        var byClock = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        byClock.RecordTeacherPresent(teacher, host);
        byClock.RecordStudentPresent(student, host, CommitKind.Booked);
        byClock.ConfirmOwnPresence(host, DateTimeOffset.UtcNow);
        byClock.Seal(host, Mutual);

        Assert.Equal(3, Edges(byHand).Count);
        Assert.Equal(Edges(byHand).OrderBy(e => e.Kind).ThenBy(e => e.From.Opaque).ToList(), Edges(byClock).OrderBy(e => e.Kind).ThenBy(e => e.From.Opaque).ToList());
    }

    // The other half: a host who DECLINES their own part ("I was not there") makes no presence key, so the class seals without raising any edge — a recorded fact, never trust on a class the host
    // says they missed (DEC-043).
    [Fact]
    public void AClockOpenedClass_WhoseHostDeclinesThemselves_SealsWithoutAnyTrustEdge()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.DeclineOwnPresence(host, DateTimeOffset.UtcNow);

        occ.Seal(host, Mutual);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void ConfirmOwnPresence_ResolvesTheCallersOwnPendingPart()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);

        var part = Assert.Single(occ.Parts, p => p.Subject == student);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(PresenceEvidence.SelfAttested, part.Evidence);
    }

    // A person must be able to say «I was not there». Without it the only honest answer available to
    // someone who did not attend is silence — and silence leaves the part Pending and blocks the seal.
    [Fact]
    public void DeclineOwnPresence_RecordsAbsence_AndStillResolvesThePart()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.DeclineOwnPresence(student, DateTimeOffset.UtcNow);

        var part = Assert.Single(occ.Parts, p => p.Subject == student);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Equal(PresenceEvidence.SelfAttested, part.Evidence);
    }

    // THE STATE THIS CHANGE EXISTS FOR: the host marked them AND they confirmed it themselves — two
    // independent people saying the same thing about the same body. Before SelfAttestedAt that was
    // indistinguishable from the host having marked them alone, which is exactly what #3089's
    // anti-gaming gate must tell apart.
    [Fact]
    public void ConfirmOwnPresence_AfterTheHostAlreadyMarkedThem_IsCorroborated()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);

        var part = Assert.Single(occ.Parts, p => p.Subject == student);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.Equal(host, part.RecordedBy);
    }

    // The host may override — they are the arbiter — but never silently. Overwriting a person's own
    // account of whether they were somewhere, leaving no trace that they said otherwise, is the shape
    // this platform exists to refuse (Article II).
    [Fact]
    public void HostResolvePresence_ContradictingASelfAttestation_RaisesPresenceDisputed()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);
        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);

        occ.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, DateTimeOffset.UtcNow);

        var disputed = Assert.Single(occ.DomainEvents.OfType<PresenceDisputed>());
        Assert.Equal(PartFulfilment.Present, disputed.SelfAttested);
        Assert.Equal(PartFulfilment.NotFulfilled, disputed.HostRuled);
        var part = Assert.Single(occ.Parts, p => p.Subject == student);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.True(part.SelfAttestedAt.HasValue, "the participant did speak; a host disagreeing does not unsay it");
    }

    // Agreement is corroboration, not a dispute. Inflating it into one makes the signal worthless exactly
    // when someone comes looking for a real dispute.
    [Fact]
    public void HostResolvePresence_AgreeingWithTheSelfAttestation_RaisesNoDispute()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);
        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);

        occ.HostResolvePresence(student, PartFulfilment.Present, host, DateTimeOffset.UtcNow);

        Assert.Empty(occ.DomainEvents.OfType<PresenceDisputed>());
    }

    // AUTHORIZATION IS PRESENCE, NOT TENANCY (#2595). A stranger has no expected part, so there is
    // nothing here for them to speak about. Note what this test does NOT do: it never supplies a tenant
    // claim — requiring one is what made the reflection surface unreachable for every student it was
    // written for, and it "had never been opened".
    [Fact]
    public void ConfirmOwnPresence_BySomeoneWithNoExpectedPart_IsRefused()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());
        var stranger = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            occ.ConfirmOwnPresence(stranger, DateTimeOffset.UtcNow));

        Assert.Equal("act.no_expected_part_for_subject", ex.Message);
    }

    // Sealing publishes the act, and a trust signal is issued ABOUT it. Rewriting presence afterwards
    // would change what that signal was issued about, after the fact.
    [Fact]
    public void HostResolvePresence_AfterSeal_IsRefused()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            occ.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, DateTimeOffset.UtcNow));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    // The point of the whole task, stated as an outcome: a self-attestation resolves the part, so the
    // occurrence can finally be sealed. The host's silence no longer takes the trust chain down with it.
    [Fact]
    public void AnOccurrenceWhoseOnlyPendingPartSelfAttests_CanBeSealed()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.ExpectPart(ActRole.Student, student);

        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);
        occ.SealOnTimeout(AlwaysAssembled);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    // ── #3098 — single-occupancy means ONE teacher, not "record this teacher once" ────────────────────
    //
    // Until #3088 nothing could produce a Present teacher part before RecordTeacherPresent ran, so the
    // guard's inability to tell "someone else holds the role" from "the role is held" was unreachable.
    // Self-attestation made it reachable, and it became a broken roster button — failing precisely for the
    // teachers conscientious enough to confirm themselves first.

    [Fact]
    public void RecordTeacherPresent_AfterThatTeacherSelfAttested_Corroborates_InsteadOfThrowing()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var teacher = ASubject();
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.ConfirmOwnPresence(teacher, DateTimeOffset.UtcNow);

        occ.RecordTeacherPresent(teacher, host);

        var part = Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.Equal(host, part.RecordedBy);
    }

    // The other half of the same defect: passing the guard must not mint a SECOND signature for one
    // teacher. One person, one part.
    [Fact]
    public void RecordTeacherPresent_AfterSelfAttestation_DoesNotAddASecondPart()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var teacher = ASubject();
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.ConfirmOwnPresence(teacher, DateTimeOffset.UtcNow);

        occ.RecordTeacherPresent(teacher, host);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
    }

    // THE TEST THAT KEEPS THIS FIX FROM BECOMING AN ABSENT CHECK. Loosening an over-strict guard is one
    // careless step away from deleting it, and a deleted guard passes every test above. Two DIFFERENT
    // teachers still cannot both hold the role — this stays RED if the guard is simply removed.
    [Fact]
    public void RecordTeacherPresent_ByADifferentTeacher_IsStillRefused()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(ASubject(), host);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            occ.RecordTeacherPresent(ASubject(), host));

        Assert.Equal("act.role_already_taken", ex.Message);
    }

    // Recording the same teacher twice by the host is idempotent — matching RecordStudentPresent, which
    // has behaved this way all along. The asymmetry between the two was the root cause, not the symptom.
    [Fact]
    public void RecordTeacherPresent_TwiceForTheSameTeacher_IsIdempotent()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var teacher = ASubject();

        occ.RecordTeacherPresent(teacher, host);
        occ.RecordTeacherPresent(teacher, host);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
    }

    // ── DEC-057 — tenant-local surrogate subject for a walk-in with no platform identity ─────────────
    //
    // A CRM client whose LinkedActorId is null cannot supply a PlatformActorId, so before this the
    // walk-in flow simply had nothing to hand ActOccurrence for such a person (#3126: named on the
    // roster, never laid as a part). DEC-057 gives the domain a place to put the fact: mint a
    // tenant-local surrogate that counts for presence-key assembly but raises and receives no trust.

    private static TrustSubjectRef ASurrogateSubject(TenantId tenant) => TrustSubjectRef.From(tenant, new ClientId(Guid.NewGuid()));

    [Fact]
    public void RecordStudentPresent_WithSurrogateSubject_AssemblesPresence()
    {
        var tenant = ATenant();
        var host = ASubject();
        var occ = ActOccurrence.Open(tenant, ASlot(), host, DateTimeOffset.UtcNow);
        var surrogate = ASurrogateSubject(tenant);

        occ.RecordStudentPresent(surrogate, host, CommitKind.WalkIn);

        var part = Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(surrogate, part.Subject);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.False(part.Subject!.Value.IsPlatformRooted);
    }

    // Sealing is never held hostage to platform-registration status — presence assembles over ANY
    // present part, platform-rooted or not.
    [Fact]
    public void Seal_WithOnlyASurrogateStudentAndHost_StillAssembles()
    {
        var tenant = ATenant();
        var host = ASubject();
        var occ = ActOccurrence.Open(tenant, ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(ASurrogateSubject(tenant), host, CommitKind.WalkIn);

        occ.SealOnTimeout(Mutual);

        var sealed_ = Assert.Single(occ.DomainEvents.OfType<OccurrenceSealed>());
        Assert.True(sealed_.PresenceKeyAssembled);
    }

    [Fact]
    public void Seal_SuppressesEligibilityForASurrogateStudent_ButNotForOthers()
    {
        var tenant = ATenant();
        var host = ASubject();
        var teacher = ASubject();
        var surrogate = ASurrogateSubject(tenant);
        var occ = ActOccurrence.Open(tenant, ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(surrogate, host, CommitKind.WalkIn);

        occ.SealOnTimeout(AlwaysAssembled);

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // Only the teacher<->host edge — the surrogate raises and receives nothing.
        Assert.Single(edges, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);
        Assert.DoesNotContain(edges, e => e.From == surrogate || e.To == surrogate);
    }

    [Fact]
    public void IssueTrustSignal_TowardASurrogateSubject_Throws()
    {
        var tenant = ATenant();
        var host = ASubject();
        var surrogate = ASurrogateSubject(tenant);
        var occ = ActOccurrence.Open(tenant, ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordStudentPresent(surrogate, host, CommitKind.WalkIn);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            occ.IssueTrustSignal(host, surrogate, ActRole.Student, TrustSentiment.Strengthened, occ.SealedAt!.Value));

        Assert.Equal("act.subject_not_platform_registered", ex.Message);
        Assert.Empty(occ.IssuedSignals);
    }

    // ── #3155 post-seal self-attestation ────────────────────────────────────

    // Build a sealed occurrence (Host present from Open) with one student the timeout recorded
    // NotFulfilled, and a second present student so the class assembled at seal.
    private static ActOccurrence SealedWithTimedOutStudent(out TrustSubjectRef host, out TrustSubjectRef timedOut)
    {
        host = ASubject();
        timedOut = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, timedOut);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.ResolvePendingPartsAsNotFulfilled(); // timedOut → Timeout NotFulfilled
        occ.SealOnTimeout(Mutual);                        // host + present student → assembled at seal
        return occ;
    }

    [Fact]
    public void SelfAttestAfterSeal_RaisesTimeoutPart_ToPresent_AndRaisesTheirHostEdge()
    {
        var occ = SealedWithTimedOutStudent(out var host, out var student);
        var before = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().Count();

        occ.SelfAttestAfterSeal(student, Mutual, DateTimeOffset.UtcNow);

        var part = occ.Parts.Single(p => p.Subject == student);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.NotNull(part.SelfAttestedAt);
        // The class was already assembled, so only this student's own edge to the host is added.
        var added = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().Skip(before).ToList();
        Assert.Contains(added, e => e.From == student && e.To == host && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void SelfAttestAfterSeal_RefusesAHostRosterNoShow()
    {
        var host = ASubject();
        var student = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, student); // HOST no-show → Host provenance
        occ.SealOnTimeout(Mutual);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SelfAttestAfterSeal(student, Mutual, DateTimeOffset.UtcNow));
        Assert.Equal("act.non_fulfilment_not_self_correctable", ex.Message);
    }

    [Fact]
    public void SelfAttestAfterSeal_RefusesAnArbiterResolution()
    {
        var host = ASubject();
        var student = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, DateTimeOffset.UtcNow); // arbiter → Host
        occ.SealOnTimeout(Mutual);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SelfAttestAfterSeal(student, Mutual, DateTimeOffset.UtcNow));
        Assert.Equal("act.non_fulfilment_not_self_correctable", ex.Message);
    }

    [Fact]
    public void SelfAttestAfterSeal_RefusesWhenNotSealed()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var s = ASubject();
        occ.ExpectPart(ActRole.Student, s);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SelfAttestAfterSeal(s, Mutual, DateTimeOffset.UtcNow));
        Assert.Equal("act.occurrence_not_sealed", ex.Message);
    }

    [Fact]
    public void SelfAttestAfterSeal_RefusesOutsideTheReflectionWindow()
    {
        var occ = SealedWithTimedOutStudent(out _, out var student);
        var afterWindow = occ.ExpectedEndAt + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SelfAttestAfterSeal(student, Mutual, afterWindow));
        Assert.Equal("act.reflection_window_closed", ex.Message);
    }

    [Fact]
    public void SelfAttestAfterSeal_Twice_RefusesTheSecond_AlreadyPresent()
    {
        var occ = SealedWithTimedOutStudent(out _, out var student);
        occ.SelfAttestAfterSeal(student, Mutual, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.SelfAttestAfterSeal(student, Mutual, DateTimeOffset.UtcNow));
        Assert.Equal("act.already_present", ex.Message);
    }

    // ── #6854 the shared «somebody else was Present» predicate ──────────────

    [Fact]
    public void HasPresentCoParticipantOf_TrueForATimedOutStudent_WhenTheHostWasPresent()
    {
        var occ = SealedWithTimedOutStudent(out _, out var timedOut);

        Assert.True(occ.HasPresentCoParticipantOf(timedOut));
    }

    // The teacher alone at their own class: the only Present part is their own, which is never their
    // co-participant — a `p.Subject == self` mutation of the predicate would wrongly qualify them.
    [Fact]
    public void HasPresentCoParticipantOf_FalseForTheHost_WhenTheOnlyOtherPartTimedOut()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, ASubject());
        occ.ResolvePendingPartsAsNotFulfilled();

        Assert.False(occ.HasPresentCoParticipantOf(host));
    }

    // ── #3161 the feed's self-attestable-door predicate ─────────────────────

    // The row exists exactly when SelfAttestAfterSeal would accept the confirmation: a Timeout part inside
    // the window. This is the positive case the feed-widening exists for.
    [Fact]
    public void IsSelfAttestableBy_TrueForATimedOutPart_WithinWindow()
    {
        var occ = SealedWithTimedOutStudent(out _, out var timedOut);

        Assert.True(occ.IsSelfAttestableBy(timedOut, DateTimeOffset.UtcNow));
    }

    // The mutation guard for the Fulfilment check: a PRESENT participant is already answered here and must
    // NOT be offered a presence door (a `!= Present` mutation of the predicate would wrongly qualify them).
    [Fact]
    public void IsSelfAttestableBy_FalseForAPresentParticipant()
    {
        var occ = SealedWithTimedOutStudent(out var host, out _);

        Assert.False(occ.IsSelfAttestableBy(host, DateTimeOffset.UtcNow));
    }

    // Provenance guard, host arm: a roster no-show is the host's word (#3088) and is not self-correctable,
    // so the feed must not offer the door. Mirrors SelfAttestAfterSeal_RefusesAHostRosterNoShow.
    [Fact]
    public void IsSelfAttestableBy_FalseForAHostRosterNoShow()
    {
        var host = ASubject();
        var student = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, student); // HOST provenance
        occ.SealOnTimeout(Mutual);

        Assert.False(occ.IsSelfAttestableBy(student, DateTimeOffset.UtcNow));
    }

    // Provenance guard, self-declared arm: a participant's own «I was not there» is their word, not this
    // correction path's — declining and then finding the class in the feed must not re-offer presence.
    [Fact]
    public void IsSelfAttestableBy_FalseForASelfDeclaredAbsence()
    {
        var host = ASubject();
        var student = ASubject();
        var present = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.ExpectPart(ActRole.Student, present);
        occ.RecordStudentPresent(present, host, CommitKind.Booked);
        occ.DeclineOwnPresence(student, DateTimeOffset.UtcNow); // SelfDeclared provenance
        occ.SealOnTimeout(Mutual);

        Assert.False(occ.IsSelfAttestableBy(student, DateTimeOffset.UtcNow));
    }

    // The window closes on the same anchor SelfAttestAfterSeal uses (ExpectedEndAt + ReflectionWindow), so
    // the feed stops offering the door at exactly the moment the aggregate would start refusing it.
    [Fact]
    public void IsSelfAttestableBy_FalseOnceTheReflectionWindowHasClosed()
    {
        var occ = SealedWithTimedOutStudent(out _, out var timedOut);
        var afterWindow = occ.ExpectedEndAt + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);

        Assert.False(occ.IsSelfAttestableBy(timedOut, afterWindow));
    }

    // Once the timed-out participant self-attests, the part is Present — the door closes, having done its job.
    [Fact]
    public void IsSelfAttestableBy_FalseAfterTheParticipantHasSelfAttested()
    {
        var occ = SealedWithTimedOutStudent(out _, out var timedOut);
        occ.SelfAttestAfterSeal(timedOut, Mutual, DateTimeOffset.UtcNow);

        Assert.False(occ.IsSelfAttestableBy(timedOut, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void JoinBySelfAttest_CreatesAPresentSelfAttestedStudentPart()
    {
        var occ = SealedWithTimedOutStudent(out _, out _);
        var newcomer = ASubject();

        occ.JoinBySelfAttest(newcomer, Mutual, DateTimeOffset.UtcNow);

        var part = occ.Parts.Single(p => p.Subject == newcomer);
        Assert.Equal(ActRole.Student, part.Role);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.NotNull(part.SelfAttestedAt);
    }

    [Fact]
    public void JoinBySelfAttest_RefusesSomeoneWhoAlreadyHasAPart()
    {
        var occ = SealedWithTimedOutStudent(out _, out var existing);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.JoinBySelfAttest(existing, Mutual, DateTimeOffset.UtcNow));
        Assert.Equal("act.part_already_exists", ex.Message);
    }

    // The full-emit case: an auto-opened class whose HOST was timed out absent seals NOT assembled, so it
    // raised NO edges. When the host later self-attests, the class assembles for the first time — every
    // present-to-present edge must appear at once, not merely the host's own incident ones.
    [Fact]
    public void HostSelfAttestAfterSeal_FirstAssembly_EmitsEveryEdge_IncludingStudentTeacher()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow); // Host PENDING
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.ExpectPart(ActRole.Student, student);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.ResolvePendingPartsAsNotFulfilled(); // host → Timeout NotFulfilled
        occ.SealOnTimeout(Mutual);                        // host absent → NOT assembled → zero edges
        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());

        occ.SelfAttestAfterSeal(host, Mutual, DateTimeOffset.UtcNow); // first assembly

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.Contains(edges, e => e.From == student && e.To == host && e.EdgeKind == ActRole.Host);
        Assert.Contains(edges, e => e.From == student && e.To == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(edges, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);
    }

    private static IPresenceProof AlwaysAssembled { get; } = new AlwaysAssembledStub();
    private static IPresenceProof NeverAssembled { get; } = new NeverAssembledStub();

    // #3155 — the post-seal re-evaluation depends on the proof reflecting the ACTUAL parts, so these tests
    // use a faithful copy of the production DEC-043 rule (host + at least one other present) rather than a
    // fixed stub. The Domain project may not reference Infrastructure where the real one lives.
    private static IPresenceProof Mutual { get; } = new MutualStub();

    // ── #3256 — post-seal corroboration of a host-marked walk-in (activates its dormant reflection edge) ──
    //
    // Owner ruling (Danylo 2026-07-22): a walk-in the host marked but who did not confirm before seal may
    // still corroborate within the reflection window. A host-mark alone is the sole source AND the
    // beneficiary (#3089/#3254), so the walk-in's reflection edges sleep until the walk-in's own word.

    private (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef WalkIn) SealedWithHostMarkedWalkIn()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.SealOnTimeout(AlwaysAssembled);
        return (occ, host, walkIn);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_FlipsHostMarkedToCorroborated_AndWakesTheDormantReflectionEdge()
    {
        var (occ, host, walkIn) = SealedWithHostMarkedWalkIn();
        var at = occ.SealedAt!.Value;

        // Dormant before: a host-marked walk-in sees none of their reflection edges.
        Assert.Empty(occ.PendingReflectionEdgesFor(walkIn, at));

        occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, at);

        var part = Assert.Single(occ.Parts, p => p.Subject == walkIn);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.Equal(host, part.RecordedBy);
        Assert.True(part.SelfAttestedAt.HasValue, "the walk-in's own word is what corroborates the host-mark");

        // Awake now: the host edge surfaces on the reflection inbox.
        var edges = occ.PendingReflectionEdgesFor(walkIn, at);
        Assert.Contains(edges, e => e.Subject == host && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_RaisesTheLedgerEdgesTheSealWithheld()
    {
        // #6366 — the seal offered the sleeping walk-in's host edge to no ledger; waking offers it, once.
        var (occ, host, walkIn) = SealedWithHostMarkedWalkIn();
        Assert.DoesNotContain(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>(), e => e.From == walkIn);
        occ.ClearDomainEvents();

        occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, occ.SealedAt!.Value);

        var raised = Assert.Single(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        Assert.Equal((walkIn, host, ActRole.Host), (raised.From, raised.To, raised.EdgeKind));
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_BeforeSeal_Throws()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, DateTimeOffset.UtcNow));
        Assert.Equal("act.occurrence_not_sealed", ex.Message);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_OutsideTheReflectionWindow_Throws()
    {
        var (occ, _, walkIn) = SealedWithHostMarkedWalkIn();
        var tooLate = occ.ExpectedEndAt + ActOccurrence.ReflectionWindow + TimeSpan.FromMinutes(1);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, tooLate));
        Assert.Equal("act.reflection_window_closed", ex.Message);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_OnABookedStudent_Throws()
    {
        // A booked student's host-mark already corroborates — the booking is independent evidence.
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var booked = ASubject();
        occ.RecordStudentPresent(booked, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.CorroborateWalkInAfterSeal(booked, AlwaysAssembled, occ.SealedAt!.Value));
        Assert.Equal("act.not_uncorroborated_host_marked_walkin", ex.Message);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_Twice_IsRefused_BecauseItIsAlreadyCorroborated()
    {
        var (occ, _, walkIn) = SealedWithHostMarkedWalkIn();
        var at = occ.SealedAt!.Value;
        occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, at);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, at));
        Assert.Equal("act.not_uncorroborated_host_marked_walkin", ex.Message);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_ForAStranger_IsRefused()
    {
        var (occ, _, _) = SealedWithHostMarkedWalkIn();
        var stranger = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(
            () => occ.CorroborateWalkInAfterSeal(stranger, AlwaysAssembled, occ.SealedAt!.Value));
        Assert.Equal("act.no_expected_part_for_subject", ex.Message);
    }

    [Fact]
    public void IsWalkInCorroborableBy_IsTrueForADormantWalkIn_AndFalseOnceCorroborated()
    {
        var (occ, _, walkIn) = SealedWithHostMarkedWalkIn();
        var at = occ.SealedAt!.Value;

        Assert.True(occ.IsWalkInCorroborableBy(walkIn, at));

        occ.CorroborateWalkInAfterSeal(walkIn, AlwaysAssembled, at);
        Assert.False(occ.IsWalkInCorroborableBy(walkIn, at));
    }

    [Fact]
    public void IsWalkInCorroborableBy_IsFalseForABookedStudent()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var booked = ASubject();
        occ.RecordStudentPresent(booked, host, CommitKind.Booked);
        occ.SealOnTimeout(AlwaysAssembled);

        Assert.False(occ.IsWalkInCorroborableBy(booked, occ.SealedAt!.Value));
    }

    // #4385 — the deferred-settlement regression: a timeout-sealed occurrence's Teacher<->Host edge has
    // no visiting student to raise it through any OTHER post-seal path, so without ReconcileLedgerEligibilities
    // it stays pending forever. This reproduces the timeout-seal shape directly on the aggregate (host +
    // teacher present, no student at all, then Seal — matching what TimeoutSealActOccurrenceHandler does)
    // and deliberately does NOT call MarkLedgerEdgesComposed, mirroring that handler's own omission.
    [Fact]
    public void ReconcileLedgerEligibilities_SettlesATimeoutSealedClassWithNoVisitingStudent()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow); // host Present
        occ.RecordTeacherPresent(teacher, host);
        occ.ResolvePendingPartsAsNotFulfilled(); // no pending parts here, but mirrors the timeout path
        occ.SealOnTimeout(Mutual); // host + teacher present → assembles → raises Teacher<->Host, uncomposed

        var raisedAtSeal = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.Single(raisedAtSeal, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);

        // Stuck: nothing composed it (TimeoutSealActOccurrenceHandler never calls MarkLedgerEdgesComposed).
        var pending = occ.PendingLedgerEdges(Mutual);
        Assert.Single(pending, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);

        var settled = occ.ReconcileLedgerEligibilities(Mutual);

        Assert.Single(settled, e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);

        // #8662 — raising an edge does not compose it: until the composing layer has appended it and marked it, a second
        // reopen offers it again (an append that failed must not lose the edge).
        Assert.Single(occ.PendingLedgerEdges(Mutual), e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);
        Assert.Single(occ.ReconcileLedgerEligibilities(Mutual), e => e.From == teacher && e.To == host && e.EdgeKind == ActRole.Host);

        occ.MarkLedgerEdgesComposed(settled);
        Assert.Empty(occ.PendingLedgerEdges(Mutual)); // no longer stuck

        // Idempotent: a reopen after the mark composes nothing new, and marking twice records the edge once.
        Assert.Empty(occ.ReconcileLedgerEligibilities(Mutual));
        occ.MarkLedgerEdgesComposed(settled);
        Assert.Single(occ.ComposedLedgerEdges);
    }

    [Fact]
    public void ReconcileLedgerEligibilities_BeforeSeal_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.ReconcileLedgerEligibilities(Mutual));
        Assert.Equal("act.occurrence_not_sealed", ex.Message);
    }

    [Fact]
    public void ReconcileLedgerEligibilities_WhenPresenceKeyNeverAssembled_ReturnsEmpty()
    {
        // A host-absent, timeout-sealed class: NOT assembled at seal, and reopening later must not
        // fabricate trust for a room nobody entered (DEC-043).
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, DateTimeOffset.UtcNow); // host Pending
        occ.ResolvePendingPartsAsNotFulfilled(); // host → Timeout NotFulfilled
        occ.SealOnTimeout(Mutual); // not assembled → nothing raised

        Assert.Empty(occ.PendingLedgerEdges(Mutual));
        Assert.Empty(occ.ReconcileLedgerEligibilities(Mutual));
    }

    // MarkLedgerEdgesComposed is what a participant-initiated seal calls (SealActOccurrenceHandler) so a
    // LATER sealed-roster reopen does not re-offer the same edges a second time into the ledger — the
    // ledger itself has no dedup (#4385 design), so double-composing would double-append.
    [Fact]
    public void MarkLedgerEdgesComposed_PreventsReconcileFromReRaisingTheSameEdge()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.SealOnTimeout(Mutual);

        var raisedAtSeal = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        occ.MarkLedgerEdgesComposed(raisedAtSeal); // what SealActOccurrenceHandler does

        Assert.Empty(occ.PendingLedgerEdges(Mutual));
        Assert.Empty(occ.ReconcileLedgerEligibilities(Mutual));
    }

    private sealed class MutualStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence)
        {
            var present = occurrence.Parts.Where(p => p.Fulfilment == PartFulfilment.Present && p.Subject.HasValue).ToList();
            var ok = present.Any(p => p.Role == ActRole.Host) && present.Any(p => p.Role != ActRole.Host);
            return ok ? new PresenceProofResult.Assembled() : new PresenceProofResult.NotFulfilled([ActRole.Host]);
        }
    }

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private sealed class NeverAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.NotFulfilled([ActRole.Student]);
    }
}
