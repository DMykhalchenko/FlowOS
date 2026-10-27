// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #6366 — a walk-in only the host attested is asleep for the host's and the teacher's LEDGERS as well as for
// reflections (owner, 2026-09-27: the +1 is not intended). Deferred until the walk-in wakes, never dropped.
// Every TrustEdgeEligibilityRaised becomes one AttendanceConfirmed entry on the To-side ledger.
public sealed class ActOccurrenceWalkInLedgerEligibilityTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef Teacher) HostOpenedWithTeacher()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        return (occ, host, teacher);
    }

    private static ParticipantPartId PartOf(ActOccurrence occ, TrustSubjectRef subject) => occ.Parts.Single(p => p.Subject == subject).Id;

    private static List<TrustEdgeEligibilityRaised> RaisedAtSeal(ActOccurrence occ, TrustSubjectRef sealedBy)
    {
        occ.ClearDomainEvents();
        occ.Seal(sealedBy, Assembled);
        return occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
    }

    private static void AssertBothLedgerEdgesFrom(IEnumerable<TrustEdgeEligibilityRaised> raised, TrustSubjectRef student, TrustSubjectRef host, TrustSubjectRef teacher)
    {
        Assert.Contains(raised, e => e.From == student && e.To == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(raised, e => e.From == student && e.To == host && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void Seal_WithholdsLedgerEdges_ForAnUncorroboratedHostMarkedWalkIn()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        var raised = RaisedAtSeal(occ, host);

        Assert.DoesNotContain(raised, e => e.From == walkIn);
        Assert.Contains(raised, e => e.From == teacher && e.To == host);
    }

    [Fact]
    public void Seal_OffersLedgerEdges_ForABookedStudent()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);
        occ.RecordStudentPresent(booked, host, CommitKind.Booked);

        AssertBothLedgerEdgesFrom(RaisedAtSeal(occ, host), booked, host, teacher);
    }

    [Fact]
    public void AWithheldWalkIn_StaysPending_ForDeferredSettlement()
    {
        var (occ, host, _) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.Seal(host, Assembled);

        Assert.DoesNotContain(occ.PendingLedgerEdges(Assembled), e => e.From == walkIn);
        Assert.DoesNotContain(occ.ReconcileLedgerEligibilities(Assembled), e => e.From == walkIn);
    }

    [Fact]
    public void Wake_ByTheWalkInsOwnConfirmationBeforeTheSeal_OffersTheirEdgesAtTheSeal()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.ConfirmOwnPresence(walkIn, DateTimeOffset.UtcNow);

        AssertBothLedgerEdgesFrom(RaisedAtSeal(occ, host), walkIn, host, teacher);
    }

    [Fact]
    public void Wake_ByACodeConfirmedAtAdding_OffersTheirEdgesAtTheSeal()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.AttachConfirmedWalkIn(walkIn, host, DateTimeOffset.UtcNow);

        AssertBothLedgerEdgesFrom(RaisedAtSeal(occ, host), walkIn, host, teacher);
    }

    [Fact]
    public void Wake_ByOwnPaymentSettledBeforeTheSeal_OffersTheirEdgesAtTheSeal()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), DateTimeOffset.UtcNow);

        AssertBothLedgerEdgesFrom(RaisedAtSeal(occ, host), walkIn, host, teacher);
    }

    // The settlement handler runs in the background, which may not compose into a ledger (inv 3). The edges
    // wait as pending until the host's own sealed-roster reopen settles them — deferred, not dropped.
    [Fact]
    public void Wake_ByOwnPaymentSettledAfterTheSeal_LeavesTheirEdgesForDeferredSettlement()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.Seal(host, Assembled);
        occ.ClearDomainEvents();

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), DateTimeOffset.UtcNow);

        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
        var settled = occ.ReconcileLedgerEligibilities(Assembled);
        AssertBothLedgerEdgesFrom(settled, walkIn, host, teacher);
        occ.MarkLedgerEdgesComposed(settled);
        Assert.Empty(occ.ReconcileLedgerEligibilities(Assembled));
    }

    [Fact]
    public void Wake_ByCorroborationAfterTheSeal_OffersTheirEdgesOnce()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.Seal(host, Assembled);
        occ.ClearDomainEvents();

        occ.CorroborateWalkInAfterSeal(walkIn, Assembled, occ.SealedAt!.Value);
        var raised = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        occ.MarkLedgerEdgesComposed(raised);

        AssertBothLedgerEdgesFrom(raised, walkIn, host, teacher);
        Assert.Equal(2, raised.Count);
        Assert.DoesNotContain(occ.ReconcileLedgerEligibilities(Assembled), e => e.From == walkIn);
    }

    // A host who timed out and confirms after the seal raises their incident edges — but not toward a walk-in
    // who is still asleep.
    [Fact]
    public void AHostConfirmingAfterTheSeal_RaisesNoEdgeFromASleepingWalkIn()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, conductor: teacher);
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.RecordTeacherPresent(teacher, teacher);
        var walkIn = ASubject();
        var booked = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.ExpectPart(ActRole.Student, booked);
        occ.RecordStudentPresent(booked, teacher, CommitKind.Booked);
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();

        occ.SelfAttestAfterSeal(host, Assembled, occ.SealedAt!.Value);
        var raised = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();

        Assert.DoesNotContain(raised, e => e.From == walkIn);
        Assert.Contains(raised, e => e.From == booked && e.To == host);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
