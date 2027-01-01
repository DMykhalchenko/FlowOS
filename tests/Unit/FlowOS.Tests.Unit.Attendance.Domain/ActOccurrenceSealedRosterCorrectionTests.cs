// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-390 (#9161) — the roster of a sealed class is correctable by the conductor or the studio owner, inside the
// reflection window, and only for a person whose trust has not moved.
public sealed class ActOccurrenceSealedRosterCorrectionTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InsideWindow = ClassEnd.AddHours(24);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef Teacher) AClassWithTeacher(TenantId? tenant)
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(tenant, SlotId.New(), host, ClassEnd, conductor: teacher);
        occ.RecordTeacherPresent(teacher, teacher);
        return (occ, host, teacher);
    }

    private static void ErrorIs(string key, Action act) => Assert.Equal(key, Assert.Throws<InvalidOperationException>(act).Message);

    [Fact]
    public void RemoveWalkInPartAfterSeal_RemovesAMistakenWalkIn_AndRaisesTheEvent()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        occ.RemoveWalkInPartAfterSeal(walkIn, teacher, actingAsStudioOwner: false, InsideWindow);

        Assert.DoesNotContain(occ.Parts, p => p.Subject == walkIn);
        var ev = Assert.Single(occ.DomainEvents.OfType<ParticipantRemovedAfterSeal>());
        Assert.Equal(walkIn, ev.Subject);
        Assert.Equal(teacher, ev.RemovedBy);
    }

    [Fact]
    public void RemoveWalkInPartAfterSeal_OnAStudioLessOccurrence_CarriesANullTenant()
    {
        var (occ, _, teacher) = AClassWithTeacher(tenant: null);
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        occ.RemoveWalkInPartAfterSeal(walkIn, teacher, actingAsStudioOwner: false, InsideWindow);

        Assert.Null(Assert.Single(occ.DomainEvents.OfType<ParticipantRemovedAfterSeal>()).TenantId);
    }

    [Fact]
    public void ThePreSealMethodStillRefusesASealedRecord()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        ErrorIs("act.occurrence_already_sealed", () => occ.RemoveWalkInPart(walkIn, teacher));
    }

    [Fact]
    public void ACorrectionOnAnOpenOccurrence_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);

        ErrorIs("act.occurrence_not_sealed", () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, InsideWindow));
    }

    [Fact]
    public void ACorrectionOnAnAbandonedOccurrence_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        occ.Abandon("slot_cancelled", ClassEnd);

        ErrorIs("act.occurrence_abandoned", () => occ.AddWalkInAfterSeal(ASubject(), teacher, false, Assembled, InsideWindow));
    }

    [Fact]
    public void ACorrection_IsAcceptedAtTheEdgeOfTheWindow_AndRefusedJustPastIt()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        ErrorIs("act.correction_window_closed",
            () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, ClassEnd + ActOccurrence.ReflectionWindow + TimeSpan.FromSeconds(1)));
        occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, ClassEnd + ActOccurrence.ReflectionWindow);
        Assert.DoesNotContain(occ.Parts, p => p.Subject == walkIn);
    }

    [Fact]
    public void ANonConductor_IsRefused_ButTheStudioOwnerMayCorrect()
    {
        var (occ, host, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        ErrorIs("act.not_conductor", () => occ.RemoveWalkInPartAfterSeal(walkIn, host, actingAsStudioOwner: false, InsideWindow));
        occ.RemoveWalkInPartAfterSeal(walkIn, host, actingAsStudioOwner: true, InsideWindow);
        Assert.DoesNotContain(occ.Parts, p => p.Subject == walkIn);
    }

    [Fact]
    public void RemoveWalkInPartAfterSeal_OnABookedPart_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);
        occ.HostResolvePresence(booked, PartFulfilment.NotFulfilled, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);

        ErrorIs("act.only_walk_in_removable", () => occ.RemoveWalkInPartAfterSeal(booked, teacher, false, InsideWindow));
    }

    [Fact]
    public void RemoveWalkInPartAfterSeal_OnAWalkInWhoCorroboratedAfterTheSeal_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);
        occ.CorroborateWalkInAfterSeal(walkIn, Assembled, InsideWindow);

        ErrorIs("act.correction_trust_moved", () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, InsideWindow));
        Assert.Contains(occ.Parts, p => p.Subject == walkIn);
    }

    [Fact]
    public void RemoveWalkInPartAfterSeal_OnAWalkInWhoIssuedASignal_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        // Their own payment wakes the edge; a sleeping one takes no signal (#13864).
        occ.RecordOwnPaymentSettled(occ.Parts.Single(p => p.Subject == walkIn).Id, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.IssueTrustSignal(walkIn, teacher, ActRole.Teacher, TrustSentiment.Strengthened, InsideWindow);

        ErrorIs("act.correction_trust_moved", () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, InsideWindow));
    }

    [Fact]
    public void RemoveWalkInPartAfterSeal_AfterAnOwnPaymentWasAsked_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);
        occ.RecordOwnPaymentRequested(occ.Parts.Single(p => p.Subject == walkIn).Id, teacher, InsideWindow);

        ErrorIs("act.walk_in_with_own_payment_not_removable", () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, InsideWindow));
    }

    // #14053 — a drawn visit does not lock a mark: it goes back to the abonement, so the event names the attendance it was drawn for.
    [Fact]
    public void RemoveWalkInPartAfterSeal_OnAPartWithADrawnMembership_RemovesIt_AndNamesTheAttendance()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        occ.Seal(teacher, Assembled);
        var person = ASubject();
        occ.AddWalkInAfterSeal(person, teacher, false, Assembled, InsideWindow, membershipId: Guid.NewGuid());
        var partId = occ.Parts.Single(p => p.Subject == person).Id.Value;

        occ.RemoveWalkInPartAfterSeal(person, teacher, false, InsideWindow);

        Assert.DoesNotContain(occ.Parts, p => p.Subject == person);
        Assert.Equal(partId, Assert.Single(occ.DomainEvents.OfType<ParticipantRemovedAfterSeal>()).PartId);
    }

    [Fact]
    public void AddWalkInAfterSeal_AddsAHostMarkedWalkIn_AndRaisesNoTrustEdge()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();
        var missed = ASubject();

        occ.AddWalkInAfterSeal(missed, teacher, false, Assembled, InsideWindow);

        var part = Assert.Single(occ.Parts, p => p.Subject == missed);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(CommitKind.WalkIn, part.CommitKind);
        Assert.Equal(PresenceEvidence.HostMarked, part.Evidence);
        Assert.Single(occ.DomainEvents.OfType<ParticipantMarkedPresent>());
        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void AddWalkInAfterSeal_ByAPhoneOnlySubject_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        occ.Seal(teacher, Assembled);

        ErrorIs("act.walk_in_requires_platform_subject", () => occ.AddWalkInAfterSeal(TrustSubjectRef.From(TenantId.New(), new ClientId(Guid.NewGuid())), teacher, false, Assembled, InsideWindow));
    }

    [Fact]
    public void HostResolvePresenceAfterSeal_FlipsAnAbsentBookerToPresent_AndRaisesTheirEdges()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booker = ASubject();
        occ.ExpectPart(ActRole.Student, booker);
        occ.RecordAllStudentsPresent(teacher);
        occ.ExpectPart(ActRole.Student, ASubject());
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.HostResolvePresence(booker, PartFulfilment.NotFulfilled, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();

        occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.Present, teacher, false, Assembled, InsideWindow);

        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Subject == booker).Fulfilment);
        var ev = Assert.Single(occ.DomainEvents.OfType<OccurrencePresenceCorrected>());
        Assert.Equal((PartFulfilment.NotFulfilled, PartFulfilment.Present), (ev.Was, ev.Now));
        Assert.Contains(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>(), e => e.From == booker);
    }

    // The same question the refusals ask, without throwing — what a surface reads to offer a key only where the aggregate will answer it.
    [Fact]
    public void CorrectionLockOf_NamesTheReasonEachRefusalWouldThrow_AndIsNullWhereACorrectionIsAllowed()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        var drawn = ASubject();
        var booker = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.AddWalkInAfterSeal(drawn, teacher, false, Assembled, InsideWindow, membershipId: Guid.NewGuid());

        string? LockOf(TrustSubjectRef who) => occ.CorrectionLockOf(occ.Parts.Single(p => p.Subject == who));

        Assert.Null(LockOf(walkIn));
        Assert.Null(LockOf(booker));
        Assert.Null(LockOf(drawn));
        Assert.Equal(occ.ExpectedEndAt + ActOccurrence.ReflectionWindow, occ.CorrectionWindowEndsAt);
    }

    // #14053 — «came» comes off after the close while the person has not answered: the edges the close raised, and the teacher's own signal
    // about them, stay as history.
    [Fact]
    public void HostResolvePresenceAfterSeal_TakesCameOffAPresentBooker_AndKeepsWhatTheCloseWrote()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booker = ASubject();
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.MarkLedgerEdgesComposed(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList());
        occ.IssueTrustSignal(teacher, booker, ActRole.Student, TrustSentiment.Strengthened, InsideWindow);
        var signals = occ.IssuedSignals.Count;
        occ.ClearDomainEvents();

        occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow);

        var part = occ.Parts.Single(p => p.Subject == booker);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Equal(signals, occ.IssuedSignals.Count);
        var ev = Assert.Single(occ.DomainEvents.OfType<OccurrencePresenceCorrected>());
        Assert.Equal(part.Id.Value, ev.PartId);
    }

    [Fact]
    public void HostResolvePresenceAfterSeal_OnABookerWhoAnswered_IsRefused()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booker = ASubject();
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.IssueTrustSignal(booker, teacher, ActRole.Teacher, TrustSentiment.Strengthened, InsideWindow);

        ErrorIs("act.correction_trust_moved",
            () => occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow));
        Assert.Equal(PartFulfilment.Present, occ.Parts.Single(p => p.Subject == booker).Fulfilment);
    }

    [Fact]
    public void HostResolvePresenceAfterSeal_OnTheHostPart_IsRefused()
    {
        var (occ, host, teacher) = AClassWithTeacher(TenantId.New());
        occ.Seal(teacher, Assembled);

        ErrorIs("act.correction_only_for_students",
            () => occ.HostResolvePresenceAfterSeal(host, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow));
    }

    [Fact]
    public void HostResolvePresenceAfterSeal_ToTheSameMark_IsANoOp()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var absent = ASubject();
        occ.ExpectPart(ActRole.Student, absent);
        occ.HostResolvePresence(absent, PartFulfilment.NotFulfilled, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();

        occ.HostResolvePresenceAfterSeal(absent, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow);

        Assert.Empty(occ.DomainEvents);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
