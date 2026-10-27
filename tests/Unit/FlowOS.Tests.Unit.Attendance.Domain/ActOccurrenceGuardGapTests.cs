// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// Attendance audit (#8611), Stage 4 — guards the aggregate enforces and no test named: the pre-seal-only participant
// words (INV matrix M23), the refusal to resolve a part back to Pending (M24) and the two refusals of JoinBySelfAttest
// (M26). Each was verified by removing its guard locally and watching the test fail.
public sealed class ActOccurrenceGuardGapTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static ActOccurrence ASealedClass(TrustSubjectRef host, TrustSubjectRef student)
    {
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);
        occurrence.Seal(host, new AlwaysAssembled());
        return occurrence;
    }

    private static ActOccurrence AnAbandonedClassExpecting(TrustSubjectRef host, TrustSubjectRef student)
    {
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.ExpectPart(ActRole.Student, student);
        occurrence.Abandon("slot_cancelled", ClassEnd);
        return occurrence;
    }

    // M24 — a ruling is a fact; "back to waiting" is not one.
    [Fact]
    public void HostResolvePresence_ToPending_IsRefused_AndTheFirstRulingOfThePartStandsUntouched()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.ExpectPart(ActRole.Student, student);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.HostResolvePresence(student, PartFulfilment.Pending, host, ClassEnd));

        Assert.Equal("act.cannot_resolve_to_pending", ex.Message);
        Assert.Equal(PartFulfilment.Pending, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
        Assert.Equal(default, Assert.Single(occurrence.Parts, p => p.Subject == student).RecordedBy);
    }

    [Fact]
    public void HostResolvePresence_ToPending_IsRefused_EvenForAPartThatIsAlreadyPresent()
    {
        var host = ASubject();
        var student = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occurrence.RecordStudentPresent(student, host, CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.HostResolvePresence(student, PartFulfilment.Pending, host, ClassEnd));

        Assert.Equal("act.cannot_resolve_to_pending", ex.Message);
        Assert.Equal(PartFulfilment.Present, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
    }

    // M23 — the participant's own word is a pre-seal act: after the seal the record is published, and an abandoned
    // class asserts nothing about who was there.
    [Fact]
    public void ConfirmOwnPresence_OnASealedOccurrence_IsRefused()
    {
        var student = ASubject();
        var occurrence = ASealedClass(ASubject(), student);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.ConfirmOwnPresence(student, ClassEnd.AddHours(1)));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.Null(Assert.Single(occurrence.Parts, p => p.Subject == student).SelfAttestedAt);
    }

    [Fact]
    public void DeclineOwnPresence_OnASealedOccurrence_IsRefused_AndTheRecordedPresenceStands()
    {
        var student = ASubject();
        var occurrence = ASealedClass(ASubject(), student);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.DeclineOwnPresence(student, ClassEnd.AddHours(1)));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
        Assert.Equal(PartFulfilment.Present, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void ConfirmOwnPresence_OnAnAbandonedOccurrence_IsRefused()
    {
        var student = ASubject();
        var occurrence = AnAbandonedClassExpecting(ASubject(), student);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.ConfirmOwnPresence(student, ClassEnd.AddHours(1)));

        Assert.Equal("act.occurrence_abandoned", ex.Message);
        Assert.Equal(PartFulfilment.Pending, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void DeclineOwnPresence_OnAnAbandonedOccurrence_IsRefused()
    {
        var student = ASubject();
        var occurrence = AnAbandonedClassExpecting(ASubject(), student);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.DeclineOwnPresence(student, ClassEnd.AddHours(1)));

        Assert.Equal("act.occurrence_abandoned", ex.Message);
        Assert.Equal(PartFulfilment.Pending, Assert.Single(occurrence.Parts, p => p.Subject == student).Fulfilment);
    }

    // M26 — joining the record after the fact needs a record (sealed) and a window (48 h from the class end).
    [Fact]
    public void JoinBySelfAttest_BeforeTheSeal_IsRefused_AndNoPartIsLaid()
    {
        var host = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        var latecomer = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.JoinBySelfAttest(latecomer, new AlwaysAssembled(), ClassEnd.AddHours(1)));

        Assert.Equal("act.occurrence_not_sealed", ex.Message);
        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == latecomer);
    }

    [Fact]
    public void JoinBySelfAttest_AfterTheReflectionWindow_IsRefused_AndNoPartIsLaid()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());
        var latecomer = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(
            () => occurrence.JoinBySelfAttest(latecomer, new AlwaysAssembled(), ClassEnd.AddHours(49)));

        Assert.Equal("act.reflection_window_closed", ex.Message);
        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == latecomer);
    }

    // The boundary the two refusals above sit either side of: 48 h exactly is still inside the window.
    [Fact]
    public void JoinBySelfAttest_ExactlyAtTheEndOfTheReflectionWindow_IsAccepted()
    {
        var occurrence = ASealedClass(ASubject(), ASubject());
        var latecomer = ASubject();

        occurrence.JoinBySelfAttest(latecomer, new AlwaysAssembled(), ClassEnd.AddHours(48));

        Assert.Equal(PartFulfilment.Present, Assert.Single(occurrence.Parts, p => p.Subject == latecomer).Fulfilment);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
