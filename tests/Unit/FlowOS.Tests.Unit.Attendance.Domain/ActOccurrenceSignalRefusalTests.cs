// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #13864 — a caller of the API names the person and the edge itself, so what the form does not offer the aggregate refuses.
public sealed class ActOccurrenceSignalRefusalTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset InsideWindow = ClassEnd.AddHours(24);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static void ErrorIs(string key, Action act) => Assert.Equal(key, Assert.Throws<InvalidOperationException>(act).Message);

    [Fact]
    public void ADormantWalkInEdge_TakesNoSignalEitherWay_UntilTheWalkInCorroborates()
    {
        var host = ASubject();
        var walkIn = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occ.RecordStudentPresent(walkIn, host, CommitKind.WalkIn);
        occ.Seal(host, Assembled);

        Assert.Empty(occ.PendingReflectionEdgesFor(walkIn, InsideWindow));
        ErrorIs("act.trust_edge_dormant", () => occ.IssueTrustSignal(walkIn, host, ActRole.Host, TrustSentiment.Strengthened, InsideWindow));
        ErrorIs("act.trust_edge_dormant", () => occ.IssueTrustSignal(host, walkIn, ActRole.Student, TrustSentiment.Strengthened, InsideWindow));
        Assert.Empty(occ.DomainEvents.OfType<TrustSignalIssued>());

        occ.CorroborateWalkInAfterSeal(walkIn, Assembled, InsideWindow);
        occ.IssueTrustSignal(walkIn, host, ActRole.Host, TrustSentiment.Strengthened, InsideWindow);
        Assert.Single(occ.DomainEvents.OfType<TrustSignalIssued>());
    }

    // #3089 — two people whose presence rests only on their own words move no trust between them.
    [Fact]
    public void TwoWhoOnlyConfirmedThemselves_MoveNoTrust()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, ClassEnd);
        occ.ExpectPart(ActRole.Student, student);
        occ.ConfirmOwnPresence(host, ClassEnd);
        occ.ConfirmOwnPresence(student, ClassEnd);
        occ.Seal(host, Assembled);

        ErrorIs("act.trust_edge_dormant", () => occ.IssueTrustSignal(student, host, ActRole.Host, TrustSentiment.Strengthened, InsideWindow));
    }

    [Theory]
    [InlineData(ActRole.Host)]
    [InlineData(ActRole.Teacher)]
    [InlineData(ActRole.Student)]
    public void NobodySignalsThemselves(ActRole role)
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(host, Assembled);
        var self = role switch { ActRole.Host => host, ActRole.Teacher => teacher, _ => student };

        ErrorIs("act.trust_signal_to_self", () => occ.IssueTrustSignal(self, self, role, TrustSentiment.Strengthened, InsideWindow));
    }

    // The retry of a lost answer reads this key: it stays what it was.
    [Fact]
    public void ARepeat_IsStillToldThatTheAnswerWasTaken()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, ClassEnd);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.Seal(host, Assembled);
        occ.IssueTrustSignal(student, host, ActRole.Host, TrustSentiment.Strengthened, InsideWindow);

        ErrorIs("act.trust_signal_already_issued", () => occ.IssueTrustSignal(student, host, ActRole.Host, TrustSentiment.Strengthened, InsideWindow));
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
