// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #7369 (DEC-233) — opening an online class through FlowOS is a self-attestation. These pin the consumer's entry
// point: it writes SelfAttested evidence on an expected part, and every other state is a quiet false.
public sealed class ActOccurrenceOnlineJoinTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occurrence, TrustSubjectRef Student, TrustSubjectRef Host) OpenWithExpectedStudent()
    {
        var host = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        var student = ASubject();
        occurrence.ExpectPart(ActRole.Student, student);
        return (occurrence, student, host);
    }

    [Fact]
    public void Join_OfAnExpectedParticipant_SetsSelfAttestedAtAndTheEvidenceReadsSelfAttested()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        var joinedAt = DateTimeOffset.UtcNow;

        var written = occurrence.TrySelfAttestFromOnlineJoin(student, joinedAt);

        var part = occurrence.Parts.Single(p => p.Subject == student);
        Assert.True(written);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(joinedAt, part.SelfAttestedAt);
        Assert.Equal(PresenceEvidence.SelfAttested, part.Evidence);
        Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>(), e => e.Subject == student);
    }

    [Fact]
    public void Join_LeavesTheCommitKindAlone()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        var before = occurrence.Parts.Single(p => p.Subject == student).CommitKind;

        occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow);

        Assert.Equal(before, occurrence.Parts.Single(p => p.Subject == student).CommitKind);
    }

    [Fact]
    public void Join_Redelivered_IsIdempotent()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        var first = DateTimeOffset.UtcNow;
        occurrence.TrySelfAttestFromOnlineJoin(student, first);

        var again = occurrence.TrySelfAttestFromOnlineJoin(student, first.AddMinutes(5));

        Assert.False(again);
        Assert.Equal(first, occurrence.Parts.Single(p => p.Subject == student).SelfAttestedAt);
        Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>(), e => e.Subject == student);
    }

    [Fact]
    public void Join_OfAParticipantWithNoExpectedPart_IsSkippedWithoutThrowing()
    {
        var (occurrence, _, _) = OpenWithExpectedStudent();
        var stranger = ASubject();

        var written = occurrence.TrySelfAttestFromOnlineJoin(stranger, DateTimeOffset.UtcNow);

        Assert.False(written);
        Assert.DoesNotContain(occurrence.Parts, p => p.Subject == stranger);
    }

    [Fact]
    public void Join_OnASealedOccurrence_IsSkippedWithoutThrowing()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(new AlwaysAssembledProof());
        Assert.Equal(OccurrenceStatus.Sealed, occurrence.Status);
        var joinedBefore = occurrence.Parts.Single(p => p.Subject == student).SelfAttestedAt;

        var written = occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.False(written);
        Assert.Equal(joinedBefore, occurrence.Parts.Single(p => p.Subject == student).SelfAttestedAt);
    }

    [Fact]
    public void Join_OnAnAbandonedOccurrence_IsSkippedWithoutThrowing()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        occurrence.Abandon("test", DateTimeOffset.UtcNow);

        Assert.False(occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow));
    }

    // The host's word is not overridden by opening a link — the control for the tests above, which write.
    [Fact]
    public void Join_AfterTheHostRecordedThemAbsent_DoesNotOverrideTheHost()
    {
        var (occurrence, student, host) = OpenWithExpectedStudent();
        occurrence.RecordPartNotFulfilled(host, ActRole.Student, student);

        var written = occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow);

        var part = occurrence.Parts.Single(p => p.Subject == student);
        Assert.False(written);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Null(part.SelfAttestedAt);
    }

    // A class the clock timed out recorded the ABSENCE of a confirmation, not a judgment (DEC-040): joining is a
    // participant's own word and may supply it, exactly as ConfirmOwnPresence would.
    [Fact]
    public void Join_OnATimeoutNonFulfilment_IsAccepted()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        occurrence.ResolvePendingPartsAsNotFulfilled();

        var written = occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow);

        Assert.True(written);
        Assert.Equal(PartFulfilment.Present, occurrence.Parts.Single(p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void Join_AfterTheHostMarkedThemPresent_IsCorroboratedOnceAndNeverDuplicated()
    {
        var (occurrence, _, host) = OpenWithExpectedStudent();
        var walkIn = ASubject();
        occurrence.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);

        Assert.True(occurrence.TrySelfAttestFromOnlineJoin(walkIn, DateTimeOffset.UtcNow));
        Assert.False(occurrence.TrySelfAttestFromOnlineJoin(walkIn, DateTimeOffset.UtcNow.AddMinutes(1)));

        Assert.Equal(PresenceEvidence.Corroborated, occurrence.Parts.Single(p => p.Subject == walkIn).Evidence);
        // One for the host's mark, one for the corroboration — the second join added nothing.
        Assert.Equal(2, occurrence.DomainEvents.OfType<ParticipantMarkedPresent>().Count(e => e.Subject == walkIn));
    }

    [Fact]
    public void Join_AfterTheParticipantDeclinedThemselves_DoesNotOverwriteTheirWord()
    {
        var (occurrence, student, _) = OpenWithExpectedStudent();
        occurrence.DeclineOwnPresence(student, DateTimeOffset.UtcNow);

        var written = occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow.AddMinutes(1));

        Assert.False(written);
        Assert.Equal(PartFulfilment.NotFulfilled, occurrence.Parts.Single(p => p.Subject == student).Fulfilment);
    }

    [Fact]
    public void HostSwitch_AfterAJoin_OverridesAndRaisesPresenceDisputed()
    {
        var (occurrence, student, host) = OpenWithExpectedStudent();
        occurrence.TrySelfAttestFromOnlineJoin(student, DateTimeOffset.UtcNow);

        occurrence.HostResolvePresence(student, PartFulfilment.NotFulfilled, host, DateTimeOffset.UtcNow);

        Assert.Equal(PartFulfilment.NotFulfilled, occurrence.Parts.Single(p => p.Subject == student).Fulfilment);
        Assert.Single(occurrence.DomainEvents.OfType<PresenceDisputed>());
    }

    private sealed class AlwaysAssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
