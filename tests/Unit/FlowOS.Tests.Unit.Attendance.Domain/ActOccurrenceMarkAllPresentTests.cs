using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #7327 (D14-T5) - «Усі прийшли»: one step marks every student still waiting for an answer present, raising the same
// ParticipantMarkedPresent per part so the trust-edge and mastery handlers need no change.
public sealed class ActOccurrenceMarkAllPresentTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    private static (ActOccurrence Occurrence, TrustSubjectRef Host, TrustSubjectRef[] Students) Roster(int students)
    {
        var host = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow.AddHours(1));
        var people = Enumerable.Range(0, students).Select(_ => ASubject()).ToArray();
        foreach (var student in people)
            occurrence.ExpectPart(ActRole.Student, student);
        occurrence.ClearDomainEvents();
        return (occurrence, host, people);
    }

    [Fact]
    public void EveryPendingStudent_BecomesPresent_AndRaisesTheSameEventAsOneAtATime()
    {
        var (occurrence, host, students) = Roster(3);

        var marked = occurrence.RecordAllStudentsPresent(host);

        Assert.Equal(3, marked);
        Assert.All(occurrence.Parts.Where(p => p.Role == ActRole.Student), p => Assert.Equal(PartFulfilment.Present, p.Fulfilment));
        var raised = occurrence.DomainEvents.OfType<ParticipantMarkedPresent>().ToList();
        Assert.Equal(3, raised.Count);
        Assert.Equal(students.OrderBy(s => s.ToString()), raised.Select(e => e.Subject).OrderBy(s => s.ToString()));
        Assert.All(raised, e => Assert.Equal(ActRole.Student, e.Role));
    }

    [Fact]
    public void ABookedStudent_StaysBooked_TheHostConfirmedTheRosterAndDidNotChangeWhatTheyCameAs()
    {
        var (occurrence, host, _) = Roster(1);

        occurrence.RecordAllStudentsPresent(host);

        Assert.Equal(CommitKind.Booked, Assert.Single(occurrence.Parts, p => p.Role == ActRole.Student).CommitKind);
        Assert.Equal(CommitKind.Booked, Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>()).CommitKind);
    }

    [Fact]
    public void RepeatingIt_IsIdempotent_AndRaisesNothing()
    {
        var (occurrence, host, _) = Roster(2);
        occurrence.RecordAllStudentsPresent(host);
        occurrence.ClearDomainEvents();

        var again = occurrence.RecordAllStudentsPresent(host);

        Assert.Equal(0, again);
        Assert.Empty(occurrence.DomainEvents);
    }

    [Fact]
    public void AStudentAlreadyMarkedNotFulfilled_IsNotOverruled()
    {
        var (occurrence, host, students) = Roster(2);
        occurrence.RecordPartNotFulfilled(host, ActRole.Student, students[0]);
        occurrence.ClearDomainEvents();

        var marked = occurrence.RecordAllStudentsPresent(host);

        Assert.Equal(1, marked);
        Assert.Equal(PartFulfilment.NotFulfilled, occurrence.Parts.Single(p => p.Subject == students[0]).Fulfilment);
        Assert.Equal(PartFulfilment.Present, occurrence.Parts.Single(p => p.Subject == students[1]).Fulfilment);
    }

    [Fact]
    public void AStudentAlreadyPresent_IsLeftAlone_AndRaisesNoSecondEvent()
    {
        var (occurrence, host, students) = Roster(2);
        occurrence.RecordStudentPresent(students[0], host, CommitKind.Booked);
        occurrence.ClearDomainEvents();

        var marked = occurrence.RecordAllStudentsPresent(host);

        Assert.Equal(1, marked);
        Assert.Equal(students[1], Assert.Single(occurrence.DomainEvents.OfType<ParticipantMarkedPresent>()).Subject);
    }

    // The host's and the teacher's parts are not an attendance list. A teacher who conducts may not rule on the host's part
    // either way (DEC-147), and the teacher is recorded by RecordTeacherPresent.
    [Fact]
    public void ThePendingHostAndTeacherParts_AreNotSweptIn()
    {
        var teacher = ASubject();
        var occurrence = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow.AddHours(1), conductor: teacher);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.ExpectPart(ActRole.Student, ASubject());
        occurrence.ClearDomainEvents();

        var marked = occurrence.RecordAllStudentsPresent(teacher);

        Assert.Equal(1, marked);
        Assert.Equal(PartFulfilment.Pending, occurrence.Parts.Single(p => p.Role == ActRole.Host).Fulfilment);
        Assert.Equal(PartFulfilment.Pending, occurrence.Parts.Single(p => p.Role == ActRole.Teacher).Fulfilment);
    }

    [Fact]
    public void OnlyTheConductorMayDoIt()
    {
        var teacher = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow.AddHours(1), conductor: teacher);
        occurrence.ExpectPart(ActRole.Student, ASubject());
        occurrence.ClearDomainEvents();

        Assert.Equal("act.not_conductor", KeyOf(() => occurrence.RecordAllStudentsPresent(ASubject())));
        Assert.Empty(occurrence.DomainEvents);
    }

    // Closing is when the roster is being reconciled, which is when the button is pressed: refusing it there would make the
    // closing form impossible (#3087). Sealed and Abandoned are final.
    [Fact]
    public void AClosingOccurrence_AllowsIt()
    {
        var (occurrence, host, _) = Roster(2);
        occurrence.AdvanceToClosing(DateTimeOffset.UtcNow.AddHours(2));
        occurrence.ClearDomainEvents();

        Assert.Equal(2, occurrence.RecordAllStudentsPresent(host));
    }

    [Fact]
    public void ASealedOccurrence_RefusesIt()
    {
        var (occurrence, host, students) = Roster(1);
        occurrence.RecordStudentPresent(students[0], host, CommitKind.Booked);
        occurrence.Seal(host, new AlwaysAssembledProof());

        Assert.Equal("act.occurrence_already_sealed", KeyOf(() => occurrence.RecordAllStudentsPresent(host)));
    }

    [Fact]
    public void AnAbandonedOccurrence_RefusesIt()
    {
        var (occurrence, host, _) = Roster(1);
        occurrence.Abandon("class_cancelled", DateTimeOffset.UtcNow);

        Assert.Equal("act.occurrence_abandoned", KeyOf(() => occurrence.RecordAllStudentsPresent(host)));
    }

    [Fact]
    public void WithNobodyPending_ItIsAZeroNotAnError()
    {
        var (occurrence, host, _) = Roster(0);

        Assert.Equal(0, occurrence.RecordAllStudentsPresent(host));
    }

    private sealed class AlwaysAssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
