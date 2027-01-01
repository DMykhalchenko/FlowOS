// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-147 (#6362) — conduct belongs to the class's teacher at the start. Every conduct write is refused to
// anyone else, the host included; with no conductor named (no teacher with a platform account, or a row older
// than DEC-147) the aggregate names nobody and the composing layer checks the host fallback.
public sealed class ActOccurrenceConductorTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    // A teacher-conducted class, opened by the teacher: the host part rests Pending (the teacher opening the
    // roster proves nothing about the host), the teacher is expected, and one student is expected.
    private static (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef Teacher, TrustSubjectRef Student) TeacherConducted()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, conductor: teacher);
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.ExpectPart(ActRole.Student, student);
        return (occ, host, teacher, student);
    }

    [Fact]
    public void Conductor_IsWhatTheOpenerNamed()
    {
        var (occ, _, teacher, _) = TeacherConducted();

        Assert.Equal(teacher, occ.Conductor);
    }

    [Fact]
    public void TheTeacher_Conducts()
    {
        var (occ, _, teacher, student) = TeacherConducted();

        occ.RecordTeacherPresent(teacher, teacher);
        occ.RecordStudentPresent(student, teacher, CommitKind.Booked);
        occ.Seal(teacher, Assembled);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    public static TheoryData<string> ConductActions => new()
    {
        "RecordStudentPresent", "RecordTeacherPresent", "RecordPartNotFulfilled", "HostResolvePresence", "RemoveWalkInPart", "Seal",
    };

    // The host is the sharpest case of "anyone else": the Host facet used to be the whole gate, so a host
    // passing any of these would mean the rule moved in the UI and not in the record.
    [Theory]
    [MemberData(nameof(ConductActions))]
    public void TheHost_IsRefused_WhenTheTeacherConducts(string action)
    {
        var (occ, host, teacher, student) = TeacherConducted();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);

        var ex = Assert.Throws<InvalidOperationException>(() => Act(occ, action, host, teacher, student, walkIn));

        Assert.Equal("act.not_conductor", ex.Message);
    }

    [Theory]
    [MemberData(nameof(ConductActions))]
    public void AStranger_IsRefused_WhenTheTeacherConducts(string action)
    {
        var (occ, _, teacher, student) = TeacherConducted();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);

        var ex = Assert.Throws<InvalidOperationException>(() => Act(occ, action, ASubject(), teacher, student, walkIn));

        Assert.Equal("act.not_conductor", ex.Message);
    }

    // The control for the two theories above: the SAME actions, performed by the teacher, succeed — so the
    // refusals are about who acts, not about the actions being impossible in this state.
    [Theory]
    [MemberData(nameof(ConductActions))]
    public void TheTeacher_Performs_EachConductAction(string action)
    {
        var (occ, _, teacher, student) = TeacherConducted();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);

        Act(occ, action, teacher, teacher, student, walkIn);
    }

    // #14053 (DEC-458) — a Host of the studio conducts beside the named teacher; the composing layer says who is a Host.
    [Theory]
    [MemberData(nameof(ConductActions))]
    public void AStudioHost_Performs_EachConductAction_BesideTheTeacher(string action)
    {
        var (occ, host, teacher, student) = TeacherConducted();
        var walkIn = ASubject();
        occ.RecordStudentPresent(walkIn, teacher, CommitKind.WalkIn);

        Act(occ, action, host, teacher, student, walkIn, actingAsHost: true);
    }

    [Fact]
    public void AStudioHostWhoClosesAnothersClass_IsNotMarkedPresentByIt_AndMaySaySoAfterwards()
    {
        var (occ, host, teacher, student) = TeacherConducted();
        occ.RecordTeacherPresent(teacher, host, actingAsHost: true);
        occ.RecordStudentPresent(student, host, CommitKind.Booked, actingAsHost: true);

        occ.Seal(host, Assembled, actingAsHost: true);

        var hostPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Equal(PartFulfilment.NotFulfilled, hostPart.Fulfilment);
        Assert.Equal(NonFulfilmentSource.Timeout, hostPart.NonFulfilmentSource);

        occ.SelfAttestAfterSeal(host, Assembled, occ.ExpectedEndAt);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // A class with no studio has no Host (#12719), so the claim to be one opens nothing there.
    [Fact]
    public void AClassWithNoStudio_IgnoresTheClaimToBeAHost()
    {
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(null, SlotId.New(), teacher, DateTimeOffset.UnixEpoch, conductor: teacher);
        var student = ASubject();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordStudentPresent(student, ASubject(), CommitKind.WalkIn, actingAsHost: true));

        Assert.Equal("act.not_conductor", ex.Message);
    }

    private static void Act(
        ActOccurrence occ, string action, TrustSubjectRef actor, TrustSubjectRef teacher, TrustSubjectRef student, TrustSubjectRef walkIn,
        bool actingAsHost = false)
    {
        switch (action)
        {
            case "RecordStudentPresent": occ.RecordStudentPresent(student, actor, CommitKind.Booked, actingAsHost); break;
            case "RecordTeacherPresent": occ.RecordTeacherPresent(teacher, actor, actingAsHost); break;
            case "RecordPartNotFulfilled": occ.RecordPartNotFulfilled(actor, ActRole.Student, student, actingAsHost); break;
            case "HostResolvePresence": occ.HostResolvePresence(walkIn, PartFulfilment.NotFulfilled, actor, DateTimeOffset.UtcNow, actingAsHost); break;
            case "RemoveWalkInPart": occ.RemoveWalkInPart(walkIn, actor, actingAsHost); break;
            case "Seal":
                occ.RecordTeacherPresent(teacher, teacher);
                occ.RecordStudentPresent(student, teacher, CommitKind.Booked);
                occ.Seal(actor, Assembled, actingAsHost);
                break;
            default: throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }
    }

    // No teacher with a platform account → nobody is named, and the aggregate does not refuse: the host
    // fallback (ANY Host of the studio) is an Identity fact the composing layer checks. This is the path
    // every occurrence written before DEC-147 is on.
    [Fact]
    public void NoConductorNamed_TheAggregateDoesNotRefuse()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);

        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(host, Assembled);

        Assert.Null(occ.Conductor);
        Assert.True(occ.IsConductor(ASubject()));
        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    [Fact]
    public void IsConductor_AnswersForTheNamedTeacherOnly()
    {
        var (occ, host, teacher, _) = TeacherConducted();

        Assert.True(occ.IsConductor(teacher));
        Assert.False(occ.IsConductor(host));
    }

    // Owner ruling 2026-09-26: a host part still Pending when the teacher closes the class is closed as not
    // fulfilled BY TIMEOUT — it neither blocks the seal nor becomes the teacher's word about the host.
    [Fact]
    public void TeacherSeal_ClosesAPendingHostPart_AsATimeout()
    {
        var (occ, _, teacher, student) = TeacherConducted();
        occ.RecordTeacherPresent(teacher, teacher);
        occ.RecordStudentPresent(student, teacher, CommitKind.Booked);

        occ.Seal(teacher, Assembled);

        var hostPart = Assert.Single(occ.Parts, p => p.Role == ActRole.Host);
        Assert.Equal(PartFulfilment.NotFulfilled, hostPart.Fulfilment);
        Assert.Equal(NonFulfilmentSource.Timeout, hostPart.NonFulfilmentSource);
    }

    // ...and a Timeout provenance is what lets the host speak for themselves afterwards.
    [Fact]
    public void AfterATeacherSeal_TheHostMayConfirmTheirOwnPresence()
    {
        var (occ, host, teacher, student) = TeacherConducted();
        occ.RecordTeacherPresent(teacher, teacher);
        occ.RecordStudentPresent(student, teacher, CommitKind.Booked);
        occ.Seal(teacher, Assembled);

        occ.SelfAttestAfterSeal(host, Assembled, DateTimeOffset.UtcNow);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // Control for the timeout conversion: with no conductor named the host conducts, and a Pending host part
    // still blocks the seal exactly as before DEC-147 — the conversion is the teacher-conducted case only.
    [Fact]
    public void WithNoConductor_APendingHostPart_StillBlocksTheSeal()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.Seal(ASubject(), Assembled));

        Assert.Equal("act.cannot_seal_with_pending_parts", ex.Message);
    }

    [Fact]
    public void TheTeacher_MayNotRuleTheHostPresent()
    {
        var (occ, host, teacher, _) = TeacherConducted();

        var ex = Assert.Throws<InvalidOperationException>(() =>
            occ.HostResolvePresence(host, PartFulfilment.Present, teacher, DateTimeOffset.UtcNow));

        Assert.Equal("act.host_part_not_rulable_by_teacher", ex.Message);
    }

    [Fact]
    public void TheTeacher_MayNotMarkTheHostAbsent()
    {
        var (occ, host, teacher, _) = TeacherConducted();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RecordPartNotFulfilled(teacher, ActRole.Host, host));

        Assert.Equal("act.host_part_not_rulable_by_teacher", ex.Message);
    }

    // A host who teaches their own class IS the conductor and rules on their own part, as before.
    [Fact]
    public void AHostConductingTheirOwnClass_RulesOnTheirOwnPart()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, conductor: host);

        occ.HostResolvePresence(host, PartFulfilment.Present, host, DateTimeOffset.UtcNow);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Role == ActRole.Host).Fulfilment);
    }

    // The participant's own acts are not conduct: a student confirms their own presence in a teacher-run class.
    [Fact]
    public void AParticipantsOwnWord_IsNotConduct()
    {
        var (occ, _, _, student) = TeacherConducted();

        occ.ConfirmOwnPresence(student, DateTimeOffset.UtcNow);

        Assert.Equal(PartFulfilment.Present, Assert.Single(occ.Parts, p => p.Subject == student).Fulfilment);
    }

    // The clock's close has no actor to check.
    [Fact]
    public void TheTimeoutSeal_NeedsNoConductor()
    {
        var (occ, _, _, _) = TeacherConducted();
        occ.ResolvePendingPartsAsNotFulfilled();

        occ.SealOnTimeout(Assembled);

        Assert.Equal(OccurrenceStatus.Sealed, occ.Status);
    }

    [Fact]
    public void AnAccountMerge_KeepsTheConductor_UnderTheSurvivingIdentity()
    {
        var (occ, _, teacher, _) = TeacherConducted();
        var survivor = ASubject();

        occ.ReassignParticipantSubject(teacher, survivor);

        Assert.Equal(survivor, occ.Conductor);
    }

    // The merge re-points the conductor even when the retired identity holds no PART here — conducting and
    // attending are different facts, and the early "nothing to re-point" return must not skip the first.
    [Fact]
    public void AnAccountMerge_KeepsTheConductor_EvenWithoutAPart()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, conductor: teacher);
        var survivor = ASubject();

        occ.ReassignParticipantSubject(teacher, survivor);

        Assert.Equal(survivor, occ.Conductor);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
