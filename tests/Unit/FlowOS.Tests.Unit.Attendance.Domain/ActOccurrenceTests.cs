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
    private static TenantId ATenant() => TenantId.New();
    private static SlotId ASlot() => SlotId.New();

    [Fact]
    public void Open_LaysHostPartAndEmitsOpened()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);

        Assert.Equal(OccurrenceStatus.Open, occ.Status);
        Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>());
    }

    [Fact]
    public void RecordTeacherPresent_AddsPartAndEmitsEvent()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        var teacher = ASubject();

        occ.RecordTeacherPresent(teacher, ASubject());

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Subject == teacher);
        Assert.Single(occ.DomainEvents.OfType<ParticipantMarkedPresent>(), e => e.Role == ActRole.Teacher);
    }

    [Fact]
    public void RecordStudentPresent_IsIdempotentPerSubject()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        var student = ASubject();

        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);
        occ.RecordStudentPresent(student, ASubject(), CommitKind.Booked);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Student && p.Subject == student);
    }

    [Fact]
    public void RecordTeacherPresent_WhenRoleAlreadyTaken_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        occ.RecordTeacherPresent(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordTeacherPresent(ASubject(), ASubject()));
        Assert.Equal("act.role_already_taken", ex.Message);
    }

    [Fact]
    public void RecordStudentPresent_WhenSubjectAlreadyHoldsTeacherRole_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        var subject = ASubject();
        occ.RecordTeacherPresent(subject, ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordStudentPresent(subject, ASubject(), CommitKind.Booked));
        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void RecordPartNotFulfilled_AddsNotFulfilledPart()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());

        occ.RecordPartNotFulfilled(ActRole.Teacher);

        Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher && p.Fulfilment == PartFulfilment.NotFulfilled);
        Assert.Single(occ.DomainEvents.OfType<PartNotFulfilled>());
    }

    [Fact]
    public void Seal_WhenAssembled_EmitsSealedEventAndEdgeEligibilities()
    {
        var (tenant, slot) = (ATenant(), ASlot());
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();

        var occ = ActOccurrence.Open(tenant, slot, host);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);

        occ.Seal(AlwaysAssembled);

        var sealed_ = Assert.Single(occ.DomainEvents.OfType<OccurrenceSealed>());
        Assert.True(sealed_.PresenceKeyAssembled);

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // student→teacher (knowledge) + student→host (space) + teacher→host (space) = 3
        Assert.Equal(3, edges.Count);
    }

    [Fact]
    public void Seal_WhenNotAssembled_SealedEventHasFalseFlag()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());

        occ.Seal(NeverAssembled);

        var sealed_ = Assert.Single(occ.DomainEvents.OfType<OccurrenceSealed>());
        Assert.False(sealed_.PresenceKeyAssembled);
        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void Seal_GroupClass_EmitsCorrectEdgeCountForMultipleStudents()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);
        occ.RecordTeacherPresent(teacher, host);

        var students = Enumerable.Range(0, 4).Select(_ => ASubject()).ToList();
        foreach (var s in students) occ.RecordStudentPresent(s, host, CommitKind.Booked);

        occ.Seal(AlwaysAssembled);

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        // 4 × (student→teacher + student→host) + 1 × (teacher→host) = 9
        Assert.Equal(9, edges.Count);
    }

    [Fact]
    public void Seal_AlreadySealed_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        occ.Seal(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.Seal(AlwaysAssembled));
        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_WhenNotSealed_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(ASubject(), ASubject(), ActRole.Teacher, TrustSentiment.Strengthened));
        Assert.Equal("act.presence_key_not_assembled", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_StudentToStudent_Throws()
    {
        var host = ASubject();
        var student1 = ASubject();
        var student2 = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);
        occ.RecordStudentPresent(student1, host, CommitKind.Booked);
        occ.RecordStudentPresent(student2, host, CommitKind.Booked);
        occ.Seal(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(student1, student2, ActRole.Student, TrustSentiment.Strengthened));
        Assert.Equal("act.student_student_edge_forbidden", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_SignallerNotInOccurrence_Throws()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);
        occ.RecordStudentPresent(ASubject(), host, CommitKind.Booked);
        occ.Seal(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(ASubject(), host, ActRole.Host, TrustSentiment.Strengthened));
        Assert.Equal("act.signaller_not_participant", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_EdgeKindMismatch_Throws()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(AlwaysAssembled);

        // Student signals towards teacher but claims edgeKind = Host (mismatch)
        var ex = Assert.Throws<InvalidOperationException>(() => occ.IssueTrustSignal(student, teacher, ActRole.Host, TrustSentiment.Strengthened));
        Assert.Equal("act.edge_nature_mismatch", ex.Message);
    }

    [Fact]
    public void IssueTrustSignal_StudentToTeacher_EmitsTrustSignalIssued()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(AlwaysAssembled);

        occ.IssueTrustSignal(student, teacher, ActRole.Teacher, TrustSentiment.Weakened);

        var signal = Assert.Single(occ.DomainEvents.OfType<TrustSignalIssued>());
        Assert.Equal(student, signal.Signaller);
        Assert.Equal(teacher, signal.Subject);
        Assert.Equal(ActRole.Teacher, signal.EdgeKind);
        Assert.Equal(TrustSentiment.Weakened, signal.Sentiment);
        Assert.Equal(occ.Id.Value, signal.OccurrenceCorrelationId);
    }

    [Fact]
    public void RecordPartNotFulfilled_OnSealedOccurrence_Throws()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject());
        occ.Seal(AlwaysAssembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordPartNotFulfilled(ActRole.Teacher));
        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    private static IPresenceProof AlwaysAssembled { get; } = new AlwaysAssembledStub();
    private static IPresenceProof NeverAssembled { get; } = new NeverAssembledStub();

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }

    private sealed class NeverAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.NotFulfilled([ActRole.Student]);
    }
}
