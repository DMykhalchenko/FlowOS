using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #3087 — the two states a class needs before anything can open one by the clock.
//
// Nothing here changes what happens today: no occurrence opens, closes or abandons itself. These are the
// transitions the rest of #3083 will drive, asserted now so that the task which DOES drive them is not also
// the task that first defines them.
public sealed class OccurrenceClosingAndAbandonTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);

    // The rule lives in the aggregate; the clock does not. Attendance may not read Scheduling's time
    // (DEC-059), so the aggregate answers a question about a moment it is HANDED rather than one it fetches.
    [Fact]
    public void AClassIsNotClosingBeforeItsOwnEndTime()
    {
        var occurrence = Open();

        Assert.False(occurrence.IsClosing(ClassEnd.AddMinutes(-1)));
        Assert.True(occurrence.IsClosing(ClassEnd));
        Assert.True(occurrence.IsClosing(ClassEnd.AddHours(3)));
    }

    [Fact]
    public void AdvancingToClosing_RaisesTheEventAClosingFormIsOfferedFrom()
    {
        var occurrence = Open();

        occurrence.AdvanceToClosing(ClassEnd);

        Assert.Equal(OccurrenceStatus.Closing, occurrence.Status);
        Assert.Single(occurrence.DomainEvents.OfType<OccurrenceClosing>());
    }

    // The sweep that will drive this runs on a timer, so it WILL see the same occurrence repeatedly. A
    // second call must be a no-op rather than a second event, or every closing form in the feed would
    // arrive once per sweep.
    [Fact]
    public void AdvancingToClosingTwice_IsIdempotent()
    {
        var occurrence = Open();

        occurrence.AdvanceToClosing(ClassEnd);
        occurrence.AdvanceToClosing(ClassEnd.AddHours(1));

        Assert.Single(occurrence.DomainEvents.OfType<OccurrenceClosing>());
    }

    [Fact]
    public void AClassThatHasNotEndedCannotBeAdvancedToClosing()
    {
        var occurrence = Open();

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.AdvanceToClosing(ClassEnd.AddMinutes(-1)));
        Assert.Equal("act.occurrence_not_yet_closing", ex.Message);
    }

    // Abandoning says the class did NOT happen. Sealing with nobody present says it happened and the room
    // was empty. Those are different claims about the world, and only the second carries a presence proof,
    // republishes attendance and can raise trust — so the aggregate must not let one stand in for the other.
    [Fact]
    public void AbandoningVoidsTheAct_WithoutClaimingAnythingAboutWhoWasThere()
    {
        var occurrence = Open();

        occurrence.Abandon("slot_cancelled", ClassEnd);

        Assert.Equal(OccurrenceStatus.Abandoned, occurrence.Status);
        var abandoned = Assert.Single(occurrence.DomainEvents.OfType<OccurrenceAbandoned>());
        Assert.Equal("slot_cancelled", abandoned.ReasonCode);
        Assert.Empty(occurrence.DomainEvents.OfType<OccurrenceSealed>());
        Assert.Empty(occurrence.DomainEvents.OfType<AttendanceMarked>());
    }

    [Fact]
    public void AbandoningTwice_IsIdempotent()
    {
        var occurrence = Open();

        occurrence.Abandon("slot_cancelled", ClassEnd);
        occurrence.Abandon("slot_cancelled", ClassEnd.AddMinutes(5));

        Assert.Single(occurrence.DomainEvents.OfType<OccurrenceAbandoned>());
    }

    [Fact]
    public void AnAbandonedClassRefusesEverythingThatWouldAssertItHappened()
    {
        var occurrence = Open();
        occurrence.Abandon("slot_cancelled", ClassEnd);

        Assert.Equal("act.occurrence_abandoned",
            Assert.Throws<InvalidOperationException>(() => occurrence.ExpectPart(ActRole.Student, ASubject())).Message);
        Assert.Equal("act.occurrence_abandoned",
            Assert.Throws<InvalidOperationException>(() => occurrence.AdvanceToClosing(ClassEnd)).Message);
        Assert.Equal("act.occurrence_abandoned",
            Assert.Throws<InvalidOperationException>(() => occurrence.SealOnTimeout(new AlwaysAssembles())).Message);
    }

    // A class being over is exactly WHEN the roster is still being reconciled — the closing form's whole
    // premise. Refusing presence in Closing would make #3088 impossible, so this pins that Closing is not
    // a lock.
    [Fact]
    public void AClassInClosingStillAcceptsPresence()
    {
        var occurrence = Open();
        var student = ASubject();
        occurrence.ExpectPart(ActRole.Student, student);

        occurrence.AdvanceToClosing(ClassEnd);
        occurrence.RecordStudentPresent(student, HostSubject, CommitKind.Booked);

        Assert.Contains(occurrence.Parts, p => p.Subject == student && p.Fulfilment == PartFulfilment.Present);
    }

    [Fact]
    public void OpeningCarriesTheEndTimeOnItsEvent_SoNobodyHasToAskScheduling()
    {
        var occurrence = Open();

        var opened = Assert.Single(occurrence.DomainEvents.OfType<ActOccurrenceOpened>());
        Assert.Equal(ClassEnd, opened.ExpectedEndAt);
        Assert.Equal(ClassEnd, occurrence.ExpectedEndAt);
    }

    private static readonly TrustSubjectRef HostSubject = ASubject();

    private static ActOccurrence Open()
        => ActOccurrence.Open(TenantId.New(), SlotId.New(), HostSubject, ClassEnd);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private sealed class AlwaysAssembles : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
