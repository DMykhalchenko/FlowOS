// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// Survivors of the second Stryker.NET pass on the Attendance domain (90.74 %): domain events the suite never asserted,
// and the guards and lookups around them. Each test fails when its mutant is applied.
public sealed class ActOccurrenceEventGapTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = ClassEnd.AddMinutes(-30);
    private static readonly DateTimeOffset After = ClassEnd.AddHours(1);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence AnOpenClass(TrustSubjectRef host, TrustSubjectRef? conductor = null) =>
        ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd, conductor: conductor);

    private static ParticipantPart PartOf(ActOccurrence occurrence, TrustSubjectRef subject) =>
        Assert.Single(occurrence.Parts, p => p.Subject == subject);

    [Fact]
    public void ConfirmOwnPresence_RaisesTheMarkedPresentEvent()
    {
        var student = ASubject();
        var occurrence = AnOpenClass(ASubject());
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();

        occurrence.ConfirmOwnPresence(student, Now);

        var raised = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(occurrence.Id, raised.OccurrenceId);
        Assert.Equal(ActRole.Student, raised.Role);
        Assert.Equal(student, raised.Subject);
        Assert.Equal(CommitKind.Booked, raised.CommitKind);
        Assert.Equal(Now, raised.OccurredAtUtc);
    }

    [Fact]
    public void RecordStudentPresent_ForAStudentAlreadyPresent_IsASilentNoOp()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.ClearDomainEvents();

        occurrence.RecordStudentPresent(student, host, CommitKind.WalkIn);

        Assert.Empty(occurrence.DomainEvents);
        Assert.Equal(CommitKind.Booked, PartOf(occurrence, student).CommitKind);
    }

    [Fact]
    public void DeclineOwnPresence_RaisesPartNotFulfilled()
    {
        var student = ASubject();
        var occurrence = AnOpenClass(ASubject());
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();

        occurrence.DeclineOwnPresence(student, Now);

        var raised = Assert.Single(occurrence.DomainEvents.OfType<PartNotFulfilled>());
        Assert.Equal(ActRole.Student, raised.Role);
        Assert.Equal(student, raised.Subject);
        Assert.Equal(Now, raised.OccurredAtUtc);
    }

    [Fact]
    public void AttachConfirmedWalkIn_ForANewPerson_RaisesTheMarkedPresentEvent()
    {
        var host = ASubject();
        var walkIn = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ClearDomainEvents();

        occurrence.AttachConfirmedWalkIn(walkIn, host, Now);

        var raised = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(walkIn, raised.Subject);
        Assert.Equal(CommitKind.WalkIn, raised.CommitKind);
        Assert.Equal(Now, raised.OccurredAtUtc);
    }

    [Fact]
    public void AttachConfirmedWalkIn_ForAPendingBooking_MarksItPresentByTheConductor_AndKeepsTheBooking()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();

        occurrence.AttachConfirmedWalkIn(student, host, Now);

        var part = PartOf(occurrence, student);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(host, part.RecordedBy);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.Equal(CommitKind.Booked, Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>()).CommitKind);
    }

    [Fact]
    public void AttachConfirmedWalkIn_ForAnAbsenceTheHostRuled_MarksItPresentByTheConductor()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordPartNotFulfilled(host, ActRole.Student, student);

        occurrence.AttachConfirmedWalkIn(student, host, Now);

        var part = PartOf(occurrence, student);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(host, part.RecordedBy);
        Assert.Null(part.NonFulfilmentSource);
    }

    [Fact]
    public void SelfAttestAfterSeal_RaisesTheMarkedPresentEvent_AndTheStudentsEdgeToTheHost()
    {
        var host = ASubject();
        var late = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, late);
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new Sequence(true));
        occurrence.ClearDomainEvents();

        occurrence.SelfAttestAfterSeal(late, new Sequence(true), After);

        var marked = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(late, marked.Subject);
        Assert.Equal(After, marked.OccurredAtUtc);
        var edge = Assert.Single(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        Assert.Equal(late, edge.From);
        Assert.Equal(host, edge.To);
        Assert.Equal(ActRole.Host, edge.EdgeKind);
    }

    [Fact]
    public void CorroborateWalkInAfterSeal_RaisesTheMarkedPresentEvent_AndTheWokenEdges()
    {
        var host = ASubject();
        var walkIn = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occurrence.Seal(host, new Sequence(true));
        occurrence.ClearDomainEvents();

        occurrence.CorroborateWalkInAfterSeal(walkIn, new Sequence(true), After);

        var marked = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(walkIn, marked.Subject);
        Assert.Equal(After, marked.OccurredAtUtc);
        var edge = Assert.Single(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        Assert.Equal(walkIn, edge.From);
        Assert.Equal(host, edge.To);
    }

    [Fact]
    public void ARecordThatAssemblesOnlyAfterTheSeal_RaisesEachEdgeOnce()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var late = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.ExpectPart(ActRole.Student, late);
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new Sequence(false));
        Assert.Empty(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        occurrence.ClearDomainEvents();

        occurrence.SelfAttestAfterSeal(late, new Sequence(false, true), After);

        var edges = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.Equal(5, edges.Count);
        Assert.Equal(5, edges.Distinct().Count());
    }

    [Fact]
    public void WithoutAPresentHost_NoEdgeIsEligible_EvenWhenTheProofIsAssembled()
    {
        var host = ASubject();
        var student = ASubject();
        var late = ASubject();
        var occurrence = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.ExpectPart(ActRole.Student, late);
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new Sequence(true));
        Assert.Empty(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        Assert.Empty(occurrence.PendingLedgerEdges(new Sequence(true)));

        occurrence.SelfAttestAfterSeal(late, new Sequence(true), After);

        Assert.Empty(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void HostResolvePresence_OnAPartNobodyAttested_RaisesNoDispute()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();

        occurrence.HostResolvePresence(student, PartFulfilment.Present, host, Now);

        Assert.Empty(occurrence.DomainEvents.OfType<PresenceDisputed>());
        Assert.Null(PartOf(occurrence, student).NonFulfilmentSource);
    }

    [Fact]
    public void HostResolvePresence_AgainstTheParticipantsOwnWord_RaisesTheDispute()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ConfirmOwnPresence(student, Now);
        occurrence.ClearDomainEvents();

        occurrence.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, After);

        var raised = Assert.Single(occurrence.DomainEvents.OfType<PresenceDisputed>());
        Assert.Equal(student, raised.Subject);
        Assert.Equal(host, raised.Host);
        Assert.Equal(PartFulfilment.Present, raised.SelfAttested);
        Assert.Equal(PartFulfilment.NotFulfilled, raised.HostRuled);
        Assert.Equal(After, raised.OccurredAtUtc);
        Assert.Equal(NonFulfilmentSource.Host, PartOf(occurrence, student).NonFulfilmentSource);
    }

    [Fact]
    public void ReassignParticipantSubject_ForARetiredConductorWithNoPart_IsNotAConflict()
    {
        var host = ASubject();
        var retired = ASubject();
        var survivor = ASubject();
        var occurrence = AnOpenClass(host, conductor: retired);
        occurrence.ExpectPart(ActRole.Student, survivor);

        occurrence.ReassignParticipantSubject(retired, survivor);

        Assert.Equal(survivor, occurrence.Conductor);
        Assert.Empty(occurrence.DomainEvents.OfType<ParticipantSubjectReassignedOnMerge>());
    }

    [Fact]
    public void Seal_OfAnAbandonedClass_IsRefusedBeforeAnyHostPartIsTouched()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occurrence = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd, conductor: teacher);
        occurrence.Abandon("slot_cancelled", Now);
        occurrence.ClearDomainEvents();

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.Seal(teacher, new Sequence(true)));

        Assert.Equal("act.occurrence_abandoned", ex.Message);
        Assert.Equal(PartFulfilment.Pending, PartOf(occurrence, host).Fulfilment);
        Assert.Empty(occurrence.DomainEvents.OfType<PartNotFulfilled>());
    }

    [Fact]
    public void Seal_ByATeacherWhoConducts_ClosesAPendingHostPartByTimeout_AndSaysSo()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occurrence = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd, conductor: teacher);
        occurrence.ClearDomainEvents();

        occurrence.Seal(teacher, new Sequence(true));

        var raised = Assert.Single(occurrence.DomainEvents.OfType<PartNotFulfilled>());
        Assert.Equal(ActRole.Host, raised.Role);
        Assert.Equal(host, raised.Subject);
        Assert.Equal(NonFulfilmentSource.Timeout, PartOf(occurrence, host).NonFulfilmentSource);
    }

    [Fact]
    public void Seal_RepublishesAttendanceMarked_ForPresentStudentsOnly_WithTheRedactionFields()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.ClearDomainEvents();

        occurrence.Seal(host, new Sequence(true));

        var marked = Assert.Single(occurrence.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(occurrence.TenantId, marked.TenantId);
        Assert.Equal(PartOf(occurrence, student).Id.Value, marked.AttendanceId.Value);
        Assert.Equal(occurrence.Id.Value, marked.BookingId.Value);
        Assert.Equal(default, marked.ClientId);
        Assert.Equal(AttendanceStatus.Present, marked.Status);
        Assert.Equal(occurrence.SealedAt, marked.OccurredAtUtc);
        Assert.Equal(occurrence.Id, marked.OccurrenceId);
    }

    [Fact]
    public void ReconcileLedgerEligibilities_RecordsTheEdgesItReturnsAmongTheDomainEvents()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new Sequence(true));
        occurrence.ClearDomainEvents();

        var returned = occurrence.ReconcileLedgerEligibilities(new Sequence(true));

        var edge = Assert.Single(returned);
        Assert.Equal(student, edge.From);
        Assert.Equal(host, edge.To);
        Assert.Equal(edge, Assert.Single(occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>()));
    }

    [Fact]
    public void AComposedEdge_HidesOnlyItself_NotAnotherEdgeOfTheSameKindOrTheSameTarget()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new Sequence(true));

        occurrence.MarkLedgerEdgesComposed([new TrustEdgeEligibilityRaised(occurrence.Id, student, host, ActRole.Host)]);

        var pending = occurrence.PendingLedgerEdges(new Sequence(true));
        Assert.Equal(2, pending.Count);
        Assert.Contains(new PendingLedgerEdge(student, teacher, ActRole.Teacher), pending);
        Assert.Contains(new PendingLedgerEdge(teacher, host, ActRole.Host), pending);
    }

    [Fact]
    public void RecordPartNotFulfilled_ConvertsThePendingPartOfThatSubject_AndNoOther()
    {
        var host = ASubject();
        var first = ASubject();
        var second = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, first);
        occurrence.ExpectPart(ActRole.Student, second);

        occurrence.RecordPartNotFulfilled(host, ActRole.Student, second);

        Assert.Equal(PartFulfilment.Pending, PartOf(occurrence, first).Fulfilment);
        Assert.Equal(PartFulfilment.NotFulfilled, PartOf(occurrence, second).Fulfilment);
        Assert.Equal(3, occurrence.Parts.Count);
    }

    [Fact]
    public void RecordPartNotFulfilled_ForAnUnnamedStudent_LeavesAnotherRolesPlaceholderPending()
    {
        var host = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Teacher);

        occurrence.RecordPartNotFulfilled(host, ActRole.Student);

        Assert.Single(occurrence.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.Pending);
        Assert.Single(occurrence.Parts, p => p.Role == ActRole.Student && p.Fulfilment == PartFulfilment.NotFulfilled);
    }

    [Fact]
    public void ThePendingReflectionEdges_NameOnlyPresentOthers()
    {
        var host = ASubject();
        var student = ASubject();
        var absent = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.RecordPartNotFulfilled(host, ActRole.Student, absent);
        occurrence.RecordPartNotFulfilled(host, ActRole.Teacher);
        occurrence.Seal(host, new Sequence(true));

        var edges = occurrence.PendingReflectionEdgesFor(host, Now);

        var edge = Assert.Single(edges);
        Assert.Equal(student, edge.Subject);
        Assert.Equal(ActRole.Student, edge.EdgeKind);
    }

    [Fact]
    public void ASignalOfOnePerson_DoesNotHideOrRefuseTheSameEdgeFromAnotherPerson()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new Sequence(true));

        occurrence.IssueTrustSignal(teacher, host, ActRole.Host, TrustSentiment.Strengthened, Now);
        occurrence.IssueTrustSignal(student, host, ActRole.Host, TrustSentiment.Strengthened, Now);

        var toHost = occurrence.PendingReflectionEdgesFor(student, Now);
        Assert.DoesNotContain(new ReflectionEdge(host, ActRole.Host), toHost);
        Assert.Contains(new ReflectionEdge(teacher, ActRole.Teacher), toHost);
        var forAnotherStudent = Assert.Single(occurrence.PendingReflectionEdgesFor(teacher, Now), e => e.Subject == student);
        Assert.Equal(ActRole.Student, forAnotherStudent.EdgeKind);
    }

    [Fact]
    public void AnotherPersonsSignal_LeavesTheEdgeOpenForThisOne()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new Sequence(true));
        occurrence.IssueTrustSignal(teacher, host, ActRole.Host, TrustSentiment.Strengthened, Now);

        Assert.Contains(new ReflectionEdge(host, ActRole.Host), occurrence.PendingReflectionEdgesFor(student, Now));
    }

    [Fact]
    public void IsSelfAttestableBy_AStranger_IsFalse()
    {
        var occurrence = AnOpenClass(ASubject());

        Assert.False(occurrence.IsSelfAttestableBy(ASubject(), Now));
    }

    [Fact]
    public void IsWalkInCorroborableBy_AStranger_IsFalse()
    {
        var host = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.Seal(host, new Sequence(true));

        Assert.False(occurrence.IsWalkInCorroborableBy(ASubject(), Now));
    }

    [Fact]
    public void IsWalkInCorroborableBy_BeforeTheSeal_IsFalse()
    {
        var host = ASubject();
        var walkIn = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        Assert.False(occurrence.IsWalkInCorroborableBy(walkIn, Now));
    }

    [Fact]
    public void TheTenantOfAStudioLessOccurrence_IsRefusedByName()
    {
        var occurrence = ActOccurrence.Open(null, SlotId.New(), ASubject(), ClassEnd);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.TenantId);

        Assert.Equal("attendance.tenant_id_not_applicable_for_studioless_occurrence", ex.Message);
    }

    [Fact]
    public void RecordOwnPaymentRequested_KeepsTheFirstInstant()
    {
        var host = ASubject();
        var walkIn = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        var partId = PartOf(occurrence, walkIn).Id;

        occurrence.RecordOwnPaymentRequested(partId, host, Now);
        occurrence.RecordOwnPaymentRequested(partId, host, After);

        Assert.Equal(Now, PartOf(occurrence, walkIn).OwnPaymentRequestedAt);
    }

    [Fact]
    public void AttendanceWindowPolicy_RefusesBadValues_ByName()
    {
        var window = Assert.Throws<ArgumentOutOfRangeException>(() => new AttendanceWindowPolicy(TimeSpan.FromMinutes(-1), 3));
        var threshold = Assert.Throws<ArgumentOutOfRangeException>(() => new AttendanceWindowPolicy(TimeSpan.Zero, 0));

        Assert.Contains("Window must be non-negative.", window.Message);
        Assert.Contains("Threshold must be at least 1.", threshold.Message);
    }

    // The proof answers from a list, one answer per call, the last one repeating: a record that assembles only after the seal is a proof that changes its mind.
    private sealed class Sequence(params bool[] answers) : IPresenceProof
    {
        private int _calls;

        public PresenceProofResult TryAssemble(ActOccurrence occurrence)
        {
            var assembled = answers[Math.Min(_calls++, answers.Length - 1)];
            return assembled ? new PresenceProofResult.Assembled() : new PresenceProofResult.NotFulfilled([]);
        }
    }
}
