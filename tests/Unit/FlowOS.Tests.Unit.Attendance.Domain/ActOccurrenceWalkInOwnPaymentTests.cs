// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-148 rule 2 (#6362, proposed) — a walk-in the conductor added without a code wakes iff their own
// provider-settled payment for this class AND the conductor's Present mark standing at the seal. Neither alone.
public sealed class ActOccurrenceWalkInOwnPaymentTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();
    private static readonly DateTimeOffset PaidAt = DateTimeOffset.UtcNow;

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occ, TrustSubjectRef Teacher, TrustSubjectRef WalkIn) WithPickerWalkIn()
    {
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow, conductor: teacher);
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.RecordTeacherPresent(teacher, teacher);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        return (occ, teacher, walkIn);
    }

    private static ParticipantPartId PartOf(ActOccurrence occ, TrustSubjectRef subject)
        => Assert.Single(occ.Parts, p => p.Subject == subject).Id;

    private static bool TeacherIsOfferedAReflectionToward(ActOccurrence occ, TrustSubjectRef teacher, TrustSubjectRef subject)
        => occ.PendingReflectionEdgesFor(teacher, DateTimeOffset.UtcNow).Any(e => e.Subject == subject);

    [Fact]
    public void PaidAndPresentAtTheSeal_Wakes()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);
        occ.Seal(teacher, Assembled);

        Assert.True(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    // The control for the test above: the same class, the same mark, no payment — still asleep.
    [Fact]
    public void PresentAtTheSeal_WithoutPayment_StaysDormant()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();

        occ.Seal(teacher, Assembled);

        Assert.False(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    // Payment alone never wakes: before the seal, the conductor's mark is not yet the mark «at the close». The
    // code-confirmed walk-in on the same unsealed class is the control — reflections ARE offered pre-seal, so
    // the paid walk-in's absence from them is the rule, not an empty answer.
    [Fact]
    public void Paid_BeforeTheSeal_IsNotYetAwake()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        var confirmed = ASubject();
        occ.AttachConfirmedWalkIn(confirmed, teacher, PaidAt);

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);

        Assert.True(TeacherIsOfferedAReflectionToward(occ, teacher, confirmed));
        Assert.False(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    // Owner: «Занятие может быть оплачено и по окончанию, и по закрытию» — money landing after the seal wakes
    // the same way money landing before it does.
    [Fact]
    public void PaidAfterTheSeal_Wakes()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.Seal(teacher, Assembled);
        Assert.False(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);

        Assert.True(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    // HostMarked is also the evidence of a walk-in the conductor ruled ABSENT. Paying does not turn an absence
    // into a presence. This pins the OUTCOME: today every caller of the dormancy predicate already skips a part
    // that is not Present, so the predicate's own Present clause is a second guard this test cannot tell apart
    // from the first (measured by deleting it: still green). It is kept so the predicate is true on its own
    // terms for the next caller.
    [Fact]
    public void PaidButRuledAbsent_StaysDormant()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.HostResolvePresence(walkIn, PartFulfilment.NotFulfilled, teacher, DateTimeOffset.UtcNow);

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);
        occ.Seal(teacher, Assembled);

        var part = Assert.Single(occ.Parts, p => p.Subject == walkIn);
        Assert.Equal(PresenceEvidence.HostMarked, part.Evidence);
        Assert.False(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    // Rule 4 — waking makes edges OFFERABLE and raises nothing: the seal already raised this part's eligibility
    // edges, and money must never append to a ledger on its own.
    [Fact]
    public void Waking_RaisesNoEligibility()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);

        Assert.DoesNotContain(occ.DomainEvents, e => e is TrustEdgeEligibilityRaised);
    }

    [Fact]
    public void TheFirstSettlement_IsKept()
    {
        var (occ, _, walkIn) = WithPickerWalkIn();

        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);
        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt.AddHours(1));

        Assert.Equal(PaidAt, Assert.Single(occ.Parts, p => p.Subject == walkIn).OwnPaymentSettledAt);
    }

    // Once payment was ASKED for, a checkout may exist and money can land at any later moment — so the part must
    // outlive it. A mistake is retracted as an absence instead.
    [Fact]
    public void AWalkInAskedToPay_CannotBeRemoved()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.RecordOwnPaymentRequested(PartOf(occ, walkIn), teacher, PaidAt);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(walkIn, teacher));

        Assert.Equal("act.walk_in_with_own_payment_not_removable", ex.Message);
    }

    // Belt and braces: a settlement stamp alone refuses too, whatever became of the request.
    [Fact]
    public void APaidWalkIn_CannotBeRemoved()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.RecordOwnPaymentSettled(PartOf(occ, walkIn), PaidAt);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(walkIn, teacher));

        Assert.Equal("act.walk_in_with_own_payment_not_removable", ex.Message);
    }

    // Asking wakes nothing — only a settlement does.
    [Fact]
    public void AskedButUnpaid_AtTheSeal_StaysDormant()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.RecordOwnPaymentRequested(PartOf(occ, walkIn), teacher, PaidAt);

        occ.Seal(teacher, Assembled);

        Assert.False(TeacherIsOfferedAReflectionToward(occ, teacher, walkIn));
    }

    [Fact]
    public void OnlyTheConductor_MayAskForPayment()
    {
        var (occ, _, walkIn) = WithPickerWalkIn();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordOwnPaymentRequested(PartOf(occ, walkIn), ASubject(), PaidAt));

        Assert.Equal("act.not_conductor", ex.Message);
    }

    // Payment is not a roster edit: it may be asked for after the seal.
    [Fact]
    public void PaymentMayBeAskedFor_AfterTheSeal()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();
        occ.Seal(teacher, Assembled);

        occ.RecordOwnPaymentRequested(PartOf(occ, walkIn), teacher, PaidAt);

        Assert.Equal(PaidAt, Assert.Single(occ.Parts, p => p.Subject == walkIn).OwnPaymentRequestedAt);
    }

    // The control: an unpaid, unasked picker walk-in is still removable, so the refusals above are the payment's.
    [Fact]
    public void AnUnpaidWalkIn_IsStillRemovable()
    {
        var (occ, teacher, walkIn) = WithPickerWalkIn();

        occ.RemoveWalkInPart(walkIn, teacher);

        Assert.DoesNotContain(occ.Parts, p => p.Subject == walkIn);
    }

    // A booking is already corroborated by its booking; rule 2 is about walk-ins only.
    [Fact]
    public void ABookedPart_IsRefused()
    {
        var (occ, teacher, _) = WithPickerWalkIn();
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);
        occ.RecordStudentPresent(booked, teacher, CommitKind.Booked);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordOwnPaymentSettled(PartOf(occ, booked), PaidAt));

        Assert.Equal("act.own_payment_only_for_walk_in", ex.Message);
    }

    [Fact]
    public void AnUnknownPart_IsRefused()
    {
        var (occ, _, _) = WithPickerWalkIn();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordOwnPaymentSettled(ParticipantPartId.New(), PaidAt));

        Assert.Equal("act.no_expected_part_for_subject", ex.Message);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
