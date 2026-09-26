// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #6366 — what the seal offers the host's and the teacher's ledgers for a walk-in the host alone attested,
// measured against a booked student in the same room. Every TrustEdgeEligibilityRaised becomes one
// AttendanceConfirmed entry on the To-side ledger (TrustEligibilityLedgerComposer).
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

    private static List<TrustEdgeEligibilityRaised> RaisedAtSeal(ActOccurrence occ, TrustSubjectRef sealedBy)
    {
        occ.ClearDomainEvents();
        occ.Seal(sealedBy, Assembled);
        return occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
    }

    [Fact]
    public void Seal_OffersLedgerEdges_ForAnUncorroboratedHostMarkedWalkIn()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        var raised = RaisedAtSeal(occ, host);

        Assert.Contains(raised, e => e.From == walkIn && e.To == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(raised, e => e.From == walkIn && e.To == host && e.EdgeKind == ActRole.Host);
    }

    [Fact]
    public void Seal_OffersTheSameLedgerEdges_ForABookedStudent()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);
        occ.RecordStudentPresent(booked, host, CommitKind.Booked);

        var raised = RaisedAtSeal(occ, host);

        Assert.Contains(raised, e => e.From == booked && e.To == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(raised, e => e.From == booked && e.To == host && e.EdgeKind == ActRole.Host);
    }

    // The contrast the issue is about: the same walk-in's REFLECTION edges sleep at the same moment.
    [Fact]
    public void Seal_LeavesTheWalkInsReflectionEdgesDormant()
    {
        var (occ, host, teacher) = HostOpenedWithTeacher();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.Seal(host, Assembled);

        Assert.DoesNotContain(occ.PendingReflectionEdgesFor(teacher, DateTimeOffset.UtcNow), e => e.Subject == walkIn);
        Assert.DoesNotContain(occ.PendingReflectionEdgesFor(host, DateTimeOffset.UtcNow), e => e.Subject == walkIn);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
