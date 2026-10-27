// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #6092, DEC-137 §4/§6 — the account-merge re-point step.
public sealed class ActOccurrenceReassignParticipantSubjectTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());
    private static TenantId ATenant() => TenantId.New();
    private static SlotId ASlot() => SlotId.New();

    [Fact]
    public void ReassignParticipantSubject_MovesEveryMatchingPartAndRaisesEvent()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var survivor = ASubject();

        occ.ReassignParticipantSubject(host, survivor);

        var hostPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Equal(survivor, hostPart.Subject);
        Assert.Equal(survivor, hostPart.RecordedBy);
        var raised = occ.DomainEvents.OfType<ParticipantSubjectReassignedOnMerge>().Single();
        Assert.Equal(occ.Id, raised.OccurrenceId);
        Assert.Equal(PlatformActorId.From(survivor.Opaque), raised.SurvivorActorId);
        Assert.Equal(PlatformActorId.From(host.Opaque), raised.RetiredActorId);
    }

    [Fact]
    public void ReassignParticipantSubject_ReassignsRecordedByIndependentlyOfSubject()
    {
        // The host records a STUDENT's presence — RecordedBy == host, Subject == student. Merging the
        // HOST's account must move RecordedBy on this part even though the part is not "about" the host.
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occ.RecordStudentPresent(student, recordedBy: host, CommitKind.WalkIn);
        var survivor = ASubject();

        occ.ReassignParticipantSubject(host, survivor);

        var studentPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(student, studentPart.Subject);
        Assert.Equal(survivor, studentPart.RecordedBy);
    }

    // #8661 — RecordedBy is its own axis: a second host who holds no part here still laid a student's part.
    [Fact]
    public void Merge_MovesRecordedBy_EvenWhenTheRetiredAccountHoldsNoPartHere()
    {
        var host = ASubject();
        var secondHost = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(ATenant(), ASlot(), host, new DateTimeOffset(2026, 10, 26, 18, 0, 0, TimeSpan.Zero));
        var student = ASubject();
        occ.RecordStudentPresent(student, recordedBy: secondHost, CommitKind.WalkIn);
        var survivor = ASubject();

        occ.ReassignParticipantSubject(secondHost, survivor);

        var studentPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Student);
        Assert.Equal(student, studentPart.Subject);
        Assert.Equal(survivor, studentPart.RecordedBy);
    }

    [Fact]
    public void ReassignParticipantSubject_WhenRetiredSubjectHoldsNoPart_IsANoOp()
    {
        var occ = ActOccurrence.Open(ATenant(), ASlot(), ASubject(), DateTimeOffset.UtcNow);
        var neverParticipated = ASubject();

        occ.ReassignParticipantSubject(neverParticipated, ASubject());

        Assert.Empty(occ.DomainEvents.OfType<ParticipantSubjectReassignedOnMerge>());
    }

    [Fact]
    public void ReassignParticipantSubject_WhenSurvivorAlreadyHoldsAPartHere_ThrowsParticipantConflict()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        var survivor = ASubject();
        occ.RecordStudentPresent(survivor, recordedBy: host, CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.ReassignParticipantSubject(host, survivor));

        Assert.Equal("act.participant_conflict_on_merge", ex.Message);
    }

    [Fact]
    public void ReassignParticipantSubject_OnASealedOccurrence_ThrowsOccurrenceAlreadySealed()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, DateTimeOffset.UtcNow);
        occ.SealOnTimeout(new AlwaysAssembledStub());

        var ex = Assert.Throws<InvalidOperationException>(() => occ.ReassignParticipantSubject(host, ASubject()));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    [Fact]
    public void ReassignParticipantSubject_OnAClosingOccurrence_Succeeds()
    {
        var host = ASubject();
        var expectedEnd = DateTimeOffset.UtcNow;
        var occ = ActOccurrence.Open(ATenant(), ASlot(), host, expectedEnd);
        occ.AdvanceToClosing(expectedEnd);
        var survivor = ASubject();

        occ.ReassignParticipantSubject(host, survivor);

        Assert.Equal(survivor, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Subject);
    }

    private sealed class AlwaysAssembledStub : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
