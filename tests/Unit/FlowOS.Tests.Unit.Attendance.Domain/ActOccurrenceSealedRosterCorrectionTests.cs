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
// reflection window, and only while that person has not answered about the class (DEC-459).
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

        ErrorIs("act.correction_person_answered", () => occ.RemoveWalkInPartAfterSeal(walkIn, teacher, false, InsideWindow));
        Assert.Contains(occ.Parts, p => p.Subject == walkIn);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyASignalThePersonGaveIsTheirAnswer_OneGivenAboutThemIsNot(bool theirOwn)
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        // Their own payment wakes the edge; a sleeping one takes no signal (#13864).
        occ.RecordOwnPaymentSettled(occ.Parts.Single(p => p.Subject == walkIn).Id, ClassEnd);
        occ.Seal(teacher, Assembled);

        if (theirOwn)
            occ.IssueTrustSignal(walkIn, teacher, ActRole.Teacher, TrustSentiment.Strengthened, InsideWindow);
        else
            occ.IssueTrustSignal(teacher, walkIn, ActRole.Student, TrustSentiment.Strengthened, InsideWindow);

        var lockKey = occ.CorrectionLockOf(occ.Parts.Single(p => p.Subject == walkIn));

        // The one who did not answer is still held by the payment, which this setup needed to wake the edge.
        Assert.Equal(theirOwn ? "act.correction_person_answered" : "act.walk_in_with_own_payment_not_removable", lockKey);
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

    // DEC-459 — a drawn visit no longer locks the row: the removal names the attendance, and the visit is returned for it.
    [Fact]
    public void RemoveWalkInPartAfterSeal_OnAPartWithADrawnMembership_RemovesIt_AndNamesTheAttendance()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        occ.Seal(teacher, Assembled);
        var person = ASubject();
        occ.AddWalkInAfterSeal(person, teacher, false, Assembled, InsideWindow, membershipId: Guid.NewGuid());
        var attendance = occ.Parts.Single(p => p.Subject == person).Id.Value;

        occ.RemoveWalkInPartAfterSeal(person, teacher, false, InsideWindow);

        Assert.DoesNotContain(occ.Parts, p => p.Subject == person);
        Assert.Equal(attendance, Assert.Single(occ.DomainEvents.OfType<ParticipantRemovedAfterSeal>()).AttendanceId);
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
        var answered = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);
        occ.RecordStudentPresent(answered, teacher, CommitKind.WalkIn);
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.AddWalkInAfterSeal(drawn, teacher, false, Assembled, InsideWindow, membershipId: Guid.NewGuid());
        occ.CorroborateWalkInAfterSeal(answered, Assembled, InsideWindow);

        string? LockOf(TrustSubjectRef who) => occ.CorrectionLockOf(occ.Parts.Single(p => p.Subject == who));

        Assert.Null(LockOf(walkIn));
        Assert.Null(LockOf(booker));
        Assert.Null(LockOf(drawn));
        Assert.Equal("act.correction_person_answered", LockOf(answered));
        Assert.Equal(occ.ExpectedEndAt + ActOccurrence.ReflectionWindow, occ.CorrectionWindowEndsAt);
    }

    [Fact]
    public void HostResolvePresenceAfterSeal_TakesThePresentMarkOffABooker_AndNamesTheAttendance()
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booker = ASubject();
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        occ.ClearDomainEvents();

        occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow);

        var part = occ.Parts.Single(p => p.Subject == booker);
        Assert.Equal(PartFulfilment.NotFulfilled, part.Fulfilment);
        Assert.Equal(part.Id.Value, Assert.Single(occ.DomainEvents.OfType<OccurrencePresenceCorrected>()).AttendanceId);
    }

    // DEC-459 — what the ledger took stays; marking the person again offers only what it has not taken, so nothing is appended twice.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MarkingABookerAgain_OffersNoEdgeTheLedgerAlreadyTook(bool composed)
    {
        var (occ, _, teacher) = AClassWithTeacher(TenantId.New());
        var booker = ASubject();
        occ.ExpectPart(ActRole.Student, booker);
        occ.HostResolvePresence(booker, PartFulfilment.Present, teacher, ClassEnd);
        occ.Seal(teacher, Assembled);
        var raisedAtSeal = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().Where(e => e.From == booker).ToList();
        Assert.NotEmpty(raisedAtSeal);
        if (composed)
            occ.MarkLedgerEdgesComposed(raisedAtSeal);
        occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.NotFulfilled, teacher, false, Assembled, InsideWindow);
        occ.ClearDomainEvents();

        occ.HostResolvePresenceAfterSeal(booker, PartFulfilment.Present, teacher, false, Assembled, InsideWindow);

        var offered = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().Count(e => e.From == booker);
        Assert.Equal(composed ? 0 : raisedAtSeal.Count, offered);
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
