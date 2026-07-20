using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #3089 — trust becomes signallable when BOTH people confirmed being there, not when the whole class
// settles, and it sleeps while both ends rest only on their own word.
//
// The two rules pull in opposite directions on purpose: the first OPENS the door (one silent participant
// must not hold everyone else's trust hostage), the second NARROWS it (two colluding accounts must not be
// able to manufacture reputation for a room nobody entered). Tested together, because a change that
// satisfies one by breaking the other would otherwise look correct.
public sealed class TrustEligibilityDecouplingTests
{
    private static readonly DateTimeOffset ClassEnd = new(2026, 7, 20, 19, 0, 0, TimeSpan.Zero);

    // THE decoupling. Before this, an edge required OccurrenceStatus.Sealed, and sealing requires every
    // part resolved — so a student who never answered kept everyone else's trust locked up.
    [Fact]
    public void AnUnsettledClassStillOffersTrust_BetweenThePeopleWhoDidConfirm()
    {
        var (occurrence, host, teacher, student) = AClassWhere(hostMarksEveryone: true);
        occurrence.ExpectPart(ActRole.Student, ASubject());   // a second student who never answers

        Assert.NotEqual(OccurrenceStatus.Sealed, occurrence.Status);

        var edges = occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(1));

        Assert.Contains(edges, e => e.Subject == teacher && e.EdgeKind == ActRole.Teacher);
        Assert.Contains(edges, e => e.Subject == host && e.EdgeKind == ActRole.Host);
    }

    // The anti-gaming gate, owner ruling 2026-07-20. Two accounts, each confirming only themselves, is
    // exactly the shape a farm has — and it is indistinguishable from an honest pair by any other signal.
    [Fact]
    public void TwoPeopleWhoOnlyConfirmedThemselves_GetNoTrustEdgeBetweenThem()
    {
        var (occurrence, _, teacher, student) = AClassWhere(hostMarksEveryone: false);

        var edges = occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(1));

        Assert.DoesNotContain(edges, e => e.Subject == teacher);
    }

    // ...and the same pair the moment ONE end has an outside witness. This is the pair that makes the rule
    // provably a GATE rather than a blanket refusal of self-attested presence: without it, a test suite
    // passes on code that simply never offers a self-attested edge at all.
    [Fact]
    public void OneCorroboratedEnd_IsEnoughToWakeTheEdge()
    {
        var (occurrence, _, teacher, student) = AClassWhere(hostMarksEveryone: false);

        // The host confirms the teacher — one outside witness on one end of the edge.
        //
        // Goes through HostResolvePresence because corroborating somebody is the ARBITER path, and this
        // test is about the arbiter. That reason still holds.
        //
        // #3098 — the reason originally written here does NOT. It said RecordTeacherPresent throws
        // `act.role_already_taken` once the teacher has self-attested, which was true when this test was
        // written and is no longer: the occupancy guard now refuses a DIFFERENT occupant rather than any
        // occupant, and the check-in path corroborates an already-present teacher instead of throwing.
        // That defect was reported from this very line and is fixed; leaving the note would have left a
        // comment describing a limitation that no longer exists — the failure mode this pair spent the day
        // removing from other people's files.
        //
        // Either path works here now. This one is kept because it says what the test means.
        occurrence.HostResolvePresence(teacher, PartFulfilment.Present, HostSubject, ClassEnd);

        var edges = occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(1));

        Assert.Contains(edges, e => e.Subject == teacher && e.EdgeKind == ActRole.Teacher);
    }

    [Fact]
    public void TheWindowIsMeasuredFromTheEndOfTheClass_NotFromWhenItWasSettled()
    {
        var (occurrence, _, teacher, student) = AClassWhere(hostMarksEveryone: true);

        Assert.NotEmpty(occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(47)));
        Assert.Empty(occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(49)));
    }

    // An act that never happened offers nothing to reflect on — sealing-with-nobody-present says the room
    // was empty, abandoning says there was no class (#3087).
    [Fact]
    public void AnAbandonedClassOffersNoTrustAtAll()
    {
        var (occurrence, _, teacher, student) = AClassWhere(hostMarksEveryone: true);

        occurrence.Abandon("slot_cancelled", ClassEnd);

        Assert.Empty(occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(1)));
    }

    // DEC-042 survives the decoupling: students never signal each other, whatever the evidence.
    [Fact]
    public void StudentsStillNeverSignalEachOther()
    {
        var (occurrence, _, _, student) = AClassWhere(hostMarksEveryone: true);
        var peer = ASubject();
        occurrence.ExpectPart(ActRole.Student, peer);
        occurrence.RecordStudentPresent(peer, HostSubject, CommitKind.Booked);

        var edges = occurrence.PendingReflectionEdgesFor(student, ClassEnd.AddHours(1));

        Assert.DoesNotContain(edges, e => e.Subject == peer);
    }

    private static readonly TrustSubjectRef HostSubject = ASubject();

    /// A class with a host, a teacher and one student. When <paramref name="hostMarksEveryone"/> the host
    /// records both as present (corroboration from outside); otherwise each confirms only themselves,
    /// which is the collusion shape.
    private static (ActOccurrence Occurrence, TrustSubjectRef Host, TrustSubjectRef Teacher, TrustSubjectRef Student) AClassWhere(bool hostMarksEveryone)
    {
        var teacher = ASubject();
        var student = ASubject();
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), HostSubject, ClassEnd);
        occurrence.ExpectPart(ActRole.Teacher, teacher);
        occurrence.ExpectPart(ActRole.Student, student);

        if (hostMarksEveryone)
        {
            occurrence.RecordTeacherPresent(teacher, HostSubject);
            occurrence.RecordStudentPresent(student, HostSubject, CommitKind.Booked);
        }
        else
        {
            occurrence.ConfirmOwnPresence(teacher, ClassEnd);
            occurrence.ConfirmOwnPresence(student, ClassEnd);
        }

        return (occurrence, HostSubject, teacher, student);
    }

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());
}
