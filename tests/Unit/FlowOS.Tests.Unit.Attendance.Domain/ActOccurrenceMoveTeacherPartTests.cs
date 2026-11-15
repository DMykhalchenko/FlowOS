// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-255 D21-K9 (#7428) — after the class is open the host moves the Teacher part to the person who actually leads.
public sealed class ActOccurrenceMoveTeacherPartTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = ClassEnd.AddMinutes(-30);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef Original) AnOpenClass()
    {
        var host = ASubject();
        var original = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd, conductor: original);
        occ.ExpectPart(ActRole.Teacher, original);
        return (occ, host, original);
    }

    private static void ErrorIs(string key, Action act) => Assert.Equal(key, Assert.Throws<InvalidOperationException>(act).Message);

    [Fact]
    public void MoveTeacherPart_MovesThePartAndTheConduct_AndKeepsTheOriginalForTheRecord()
    {
        var (occ, host, original) = AnOpenClass();
        var actual = ASubject();

        occ.MoveTeacherPart(actual, host, actingAsHost: true, Now);

        var part = Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
        Assert.Equal(actual, part.Subject);
        Assert.Equal(PartFulfilment.Pending, part.Fulfilment);
        Assert.True(occ.IsConductor(actual));
        Assert.False(occ.IsConductor(original));
        Assert.Equal(original, occ.OriginalLeader);
        var ev = Assert.Single(occ.DomainEvents.OfType<TeacherPartMoved>());
        Assert.Equal(original, ev.From);
        Assert.Equal(actual, ev.To);
    }

    [Fact]
    public void MoveTeacherPart_ALeaderAlreadyMarkedPresent_NoLongerHoldsAPresentPart()
    {
        var (occ, host, original) = AnOpenClass();
        occ.RecordTeacherPresent(original, original);
        var actual = ASubject();

        occ.MoveTeacherPart(actual, host, actingAsHost: true, Now);

        Assert.DoesNotContain(occ.Parts, p => p.Subject == original);
        var part = Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher);
        Assert.Equal(actual, part.Subject);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(host, part.RecordedBy);
        Assert.Null(part.SelfAttestedAt);
    }

    [Fact]
    public void MoveTeacherPart_ThenSeal_OnlyTheActualLeaderIsPresent()
    {
        var (occ, host, original) = AnOpenClass();
        var actual = ASubject();
        occ.MoveTeacherPart(actual, host, actingAsHost: true, Now);
        occ.RecordTeacherPresent(actual, actual);
        occ.ConfirmOwnPresence(host, Now);

        occ.Seal(actual, new AlwaysAssembledProof());

        var present = occ.Parts.Where(p => p.Fulfilment == PartFulfilment.Present && p.Role == ActRole.Teacher).ToList();
        Assert.Equal(actual, Assert.Single(present).Subject);
        Assert.DoesNotContain(occ.Parts, p => p.Subject == original);
    }

    [Fact]
    public void MoveTeacherPart_ASecondMove_KeepsTheFirstLeaderAsTheOriginal()
    {
        var (occ, host, original) = AnOpenClass();

        occ.MoveTeacherPart(ASubject(), host, actingAsHost: true, Now);
        occ.MoveTeacherPart(ASubject(), host, actingAsHost: true, Now);

        Assert.Equal(original, occ.OriginalLeader);
    }

    [Fact]
    public void MoveTeacherPart_ToTheCurrentLeader_ChangesNothing()
    {
        var (occ, host, original) = AnOpenClass();

        occ.MoveTeacherPart(original, host, actingAsHost: true, Now);

        Assert.Empty(occ.DomainEvents.OfType<TeacherPartMoved>());
        Assert.Null(occ.OriginalLeader);
    }

    [Fact]
    public void MoveTeacherPart_ForAClassWithNoTeacherPart_LaysOneForTheNewLeader()
    {
        var host = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd);
        var actual = ASubject();

        occ.MoveTeacherPart(actual, host, actingAsHost: true, Now);

        Assert.Equal(actual, Assert.Single(occ.Parts, p => p.Role == ActRole.Teacher).Subject);
        Assert.Null(occ.OriginalLeader);
        Assert.Null(Assert.Single(occ.DomainEvents.OfType<TeacherPartMoved>()).From);
    }

    [Fact]
    public void MoveTeacherPart_RefusesAnyoneWhoIsNotTheHost()
    {
        var (occ, _, original) = AnOpenClass();

        ErrorIs("act.not_host", () => occ.MoveTeacherPart(ASubject(), original, actingAsHost: false, Now));
    }

    [Fact]
    public void MoveTeacherPart_AcceptsTheHostPartSubject_WithoutTheComposingLayersWord()
    {
        var (occ, host, _) = AnOpenClass();

        occ.MoveTeacherPart(ASubject(), host, actingAsHost: false, Now);

        Assert.Single(occ.DomainEvents.OfType<TeacherPartMoved>());
    }

    [Fact]
    public void MoveTeacherPart_RefusesASealedOccurrence()
    {
        var host = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd, conductor: host);
        occ.Seal(host, new AlwaysAssembledProof());

        ErrorIs("act.occurrence_already_sealed", () => occ.MoveTeacherPart(ASubject(), host, actingAsHost: true, Now));
    }

    [Fact]
    public void MoveTeacherPart_RefusesAPersonWhoAlreadyHoldsAnotherRole()
    {
        var (occ, host, _) = AnOpenClass();

        ErrorIs("act.subject_already_holds_role", () => occ.MoveTeacherPart(host, host, actingAsHost: true, Now));
    }

    private sealed class AlwaysAssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
