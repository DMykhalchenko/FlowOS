// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #8982 — survivors of the first Stryker.NET run on the Attendance domain: guards and events the suite never pinned,
// so removing the line left every test green. Each test below fails when its mutant is applied.
public sealed class ActOccurrenceMutationGapTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence AnOpenClass(TrustSubjectRef host) =>
        ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);

    private static ActOccurrence ASealedClass(TrustSubjectRef host, TrustSubjectRef student)
    {
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new AlwaysAssembled());
        return occurrence;
    }

    [Fact]
    public void RecordTeacherPresent_OnASealedOccurrence_IsRefused_AndNoTeacherIsLaid()
    {
        var host = ASubject();
        var occurrence = ASealedClass(host, ASubject());
        var teacher = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.RecordTeacherPresent(teacher, host));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == teacher);
    }

    [Fact]
    public void RecordStudentPresent_OnASealedOccurrence_IsRefused_AndNoStudentIsLaid()
    {
        var host = ASubject();
        var occurrence = ASealedClass(host, ASubject());
        var latecomer = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.RecordStudentPresent(latecomer, host, CommitKind.WalkIn));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == latecomer);
    }

    [Fact]
    public void Seal_OnAnAlreadySealedOccurrence_IsRefused()
    {
        var host = ASubject();
        var occurrence = ASealedClass(host, ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.Seal(host, new AlwaysAssembled()));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void ResolvePendingPartsAsNotFulfilled_OnASealedOccurrence_IsRefused()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.ResolvePendingPartsAsNotFulfilled());

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void Abandon_OnASealedOccurrence_IsRefused()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.Abandon("slot_cancelled", ClassEnd));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void AdvanceToClosing_OnASealedOccurrence_IsRefused()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.AdvanceToClosing(ClassEnd));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.Equal(OccurrenceStatus.Sealed, occurrence.Status);
    }

    [Fact]
    public void MarkMoved_OnASealedOccurrence_IsRefused()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.MarkMoved(ClassEnd));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.Equal(OccurrenceStatus.Sealed, occurrence.Status);
    }

    [Fact]
    public void Abandon_WithABlankReason_IsRefused()
    {
        var occurrence = AnOpenClass(ASubject());

        Assert.Throws<ArgumentException>(() => occurrence.Abandon(" ", ClassEnd));
    }

    [Fact]
    public void RecordTeacherPresent_ForASubjectAlreadyHoldingAnotherRole_IsRefused()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.RecordTeacherPresent(student, host));

        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void RecordStudentPresent_ForASubjectAlreadyHoldingAnotherRole_IsRefused()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.RecordTeacherPresent(teacher, host);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.RecordStudentPresent(teacher, host, CommitKind.Booked));

        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    [Fact]
    public void RecordStudentPresent_ForAPendingPlaceholder_RaisesTheMarkedPresentEvent()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();

        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var raised = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(student, raised.Subject);
        Assert.Equal(CommitKind.Booked, raised.CommitKind);
    }

    [Fact]
    public void JoinBySelfAttest_ForASubjectWhoAlreadyHasAPart_IsRefused_AndNoSecondPartIsLaid()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = ASealedClass(host, student);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.JoinBySelfAttest(student, new AlwaysAssembled(), ClassEnd.AddHours(1)));

        Assert.Equal("act.part_already_exists", ex.Message);
        Assert.Single(occurrence.Parts, p => p.Subject == student);
    }

    [Fact]
    public void JoinBySelfAttest_RaisesTheMarkedPresentEvent()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());
        var latecomer = ASubject();
        occurrence.ClearDomainEvents();

        occurrence.JoinBySelfAttest(latecomer, new AlwaysAssembled(), ClassEnd.AddHours(1));

        var raised = Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Equal(latecomer, raised.Subject);
    }

    [Fact]
    public void ResolvePendingPartsAsNotFulfilled_RaisesOnePartNotFulfilledPerPendingPart()
    {
        var host = ASubject();
        var first = ASubject();
        var second = ASubject();
        var occurrence = AnOpenClass(host);
        occurrence.ExpectPart(ActRole.Student, first);
        occurrence.ExpectPart(ActRole.Student, second);
        occurrence.ClearDomainEvents();

        occurrence.ResolvePendingPartsAsNotFulfilled();

        var raised = occurrence.DomainEvents.OfType<PartNotFulfilled>().Select(e => e.Subject).ToList();
        Assert.Contains(first, raised);
        Assert.Contains(second, raised);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
