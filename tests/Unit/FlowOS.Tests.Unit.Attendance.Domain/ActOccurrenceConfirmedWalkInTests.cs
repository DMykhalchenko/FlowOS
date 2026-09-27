// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// DEC-148 rule 1 (#6362, proposed) — a person the conductor adds by phone, who confirmed the code sent to that
// phone, is a walk-in on their OWN word: not the dormant host-marked walk-in #3241 describes.
public sealed class ActOccurrenceConfirmedWalkInTests
{
    private static readonly IPresenceProof Assembled = new AlwaysAssembled();
    private static readonly DateTimeOffset ConfirmedAt = DateTimeOffset.UtcNow;

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static (ActOccurrence Occ, TrustSubjectRef Host, TrustSubjectRef Teacher) TeacherConducted()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow, conductor: teacher);
        occ.ExpectPart(ActRole.Teacher, teacher);
        return (occ, host, teacher);
    }

    [Fact]
    public void AConfirmedWalkIn_IsPresent_AndCorroborated()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt);

        var part = Assert.Single(occ.Parts, p => p.Subject == person);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(CommitKind.WalkIn, part.CommitKind);
        Assert.Equal(PresenceEvidence.Corroborated, part.Evidence);
        Assert.Equal(teacher, part.RecordedBy);
    }

    // The point of the rule, and its control in the same test: after the seal, the teacher's reflection toward
    // a code-confirmed walk-in is OFFERED, while one toward a picker-added walk-in (no code) is still asleep.
    [Fact]
    public void AConfirmedWalkIn_IsNotDormant_WhereAPickerWalkInIs()
    {
        var (occ, _, teacher) = TeacherConducted();
        var confirmed = ASubject();
        var picked = ASubject();
        occ.RecordTeacherPresent(teacher, teacher);
        occ.AttachConfirmedWalkIn(confirmed, teacher, ConfirmedAt);
        occ.RecordStudentPresent(picked, teacher, CommitKind.WalkIn);
        occ.Seal(teacher, Assembled);

        var edges = occ.PendingReflectionEdgesFor(teacher, DateTimeOffset.UtcNow);

        Assert.Contains(edges, e => e.Subject == confirmed);
        Assert.DoesNotContain(edges, e => e.Subject == picked);
    }

    [Fact]
    public void ReAddingTheSamePerson_MakesNoSecondPart()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt);
        occ.ClearDomainEvents();
        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt.AddMinutes(2));

        Assert.Single(occ.Parts, p => p.Subject == person);
        Assert.Empty(occ.DomainEvents);
    }

    // A booked person who arrives and confirms stays a booking — the code corroborates it; it does not turn
    // them into a walk-in.
    [Fact]
    public void ABookedPerson_WhoConfirms_StaysABooking()
    {
        var (occ, _, teacher) = TeacherConducted();
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);

        occ.AttachConfirmedWalkIn(booked, teacher, ConfirmedAt);

        var part = Assert.Single(occ.Parts, p => p.Subject == booked);
        Assert.Equal(PartFulfilment.Present, part.Fulfilment);
        Assert.Equal(CommitKind.Booked, part.CommitKind);
        Assert.NotNull(part.SelfAttestedAt);
    }

    // A walk-in the picker added without a code, who then confirms one, is woken — the same state #3256's
    // post-seal corroboration reaches, earlier.
    [Fact]
    public void APickerWalkIn_WhoConfirms_IsCorroborated()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();
        occ.RecordStudentPresent(person, teacher, CommitKind.WalkIn);

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt);

        Assert.Equal(PresenceEvidence.Corroborated, Assert.Single(occ.Parts, p => p.Subject == person).Evidence);
    }

    // The person's own word is theirs: a confirmed walk-in cannot be hard-removed (the rule #3932 already holds
    // for a self-corroborated one), and is retracted as an absence instead.
    [Fact]
    public void AConfirmedWalkIn_CannotBeRemoved()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();
        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.RemoveWalkInPart(person, teacher));

        Assert.Equal("act.corroborated_walk_in_not_removable", ex.Message);
    }

    // #6398 — the membership the caller resolved (UsableMembershipLookup, at admission) is stamped onto a
    // genuinely NEW walk-in part, so the seal can draw on it without re-resolving (#3104's discipline,
    // repeated for the walk-in path).
    [Fact]
    public void ANewWalkIn_RecordsTheMembershipTheCallerResolved()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();
        var membershipId = Guid.NewGuid();

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt, membershipId);

        Assert.Equal(membershipId, Assert.Single(occ.Parts, p => p.Subject == person).MembershipId);
    }

    // Null is pay-per-class, not a failure (#3096) — same convention as Booking.MembershipId.
    [Fact]
    public void ANewWalkIn_WithNoUsableMembership_RecordsNone()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt, membershipId: null);

        Assert.Null(Assert.Single(occ.Parts, p => p.Subject == person).MembershipId);
    }

    // Read once, never re-resolved (#3104's discipline): a second attach for the same, already-corroborated
    // person is the early-return no-op ReAddingTheSamePerson_MakesNoSecondPart already proves; this shows the
    // membership specifically survives that no-op rather than being overwritten by a different value.
    [Fact]
    public void ReAddingTheSamePerson_DoesNotOverwriteTheRecordedMembership()
    {
        var (occ, _, teacher) = TeacherConducted();
        var person = ASubject();
        var originalMembership = Guid.NewGuid();
        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt, originalMembership);

        occ.AttachConfirmedWalkIn(person, teacher, ConfirmedAt.AddMinutes(2), Guid.NewGuid());

        Assert.Equal(originalMembership, Assert.Single(occ.Parts, p => p.Subject == person).MembershipId);
    }

    // A booked person's membership lives on Booking.MembershipId, resolved by the booking path — never on
    // the ParticipantPart. Passing one here must not create a second, competing record of it.
    [Fact]
    public void ABookedPerson_WhoConfirms_RecordsNoMembershipOnThePart()
    {
        var (occ, _, teacher) = TeacherConducted();
        var booked = ASubject();
        occ.ExpectPart(ActRole.Student, booked);

        occ.AttachConfirmedWalkIn(booked, teacher, ConfirmedAt, Guid.NewGuid());

        Assert.Null(Assert.Single(occ.Parts, p => p.Subject == booked).MembershipId);
    }

    [Fact]
    public void OnlyTheConductor_MayAttach()
    {
        var (occ, host, _) = TeacherConducted();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.AttachConfirmedWalkIn(ASubject(), host, ConfirmedAt));

        Assert.Equal("act.not_conductor", ex.Message);
    }

    // A code proves a phone, and a phone is a platform account — never a tenant-local surrogate (DEC-057,
    // which is #6365's anonymous path, not this one).
    [Fact]
    public void ASurrogateSubject_IsRefused()
    {
        var (occ, _, teacher) = TeacherConducted();
        var surrogate = TrustSubjectRef.From(occ.TenantId, new ClientId(Guid.NewGuid()));

        var ex = Assert.Throws<InvalidOperationException>(() => occ.AttachConfirmedWalkIn(surrogate, teacher, ConfirmedAt));

        Assert.Equal("act.walk_in_requires_platform_subject", ex.Message);
    }

    [Fact]
    public void ASealedClass_TakesNoOne()
    {
        var (occ, _, teacher) = TeacherConducted();
        occ.RecordTeacherPresent(teacher, teacher);
        occ.Seal(teacher, Assembled);

        var ex = Assert.Throws<InvalidOperationException>(() => occ.AttachConfirmedWalkIn(ASubject(), teacher, ConfirmedAt));

        Assert.Equal("act.occurrence_already_sealed", ex.Message);
    }

    // `Closing` still allows roster edits (EnsureOpen) — the canon's «until the class is sealed».
    [Fact]
    public void AClosingClass_StillTakesALatecomer()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow.AddMinutes(-1), conductor: teacher);
        occ.AdvanceToClosing(DateTimeOffset.UtcNow);

        occ.AttachConfirmedWalkIn(ASubject(), teacher, ConfirmedAt);

        Assert.Equal(OccurrenceStatus.Closing, occ.Status);
    }

    [Fact]
    public void TheClassHost_CannotBeAddedAsAStudent()
    {
        var (occ, host, teacher) = TeacherConducted();

        var ex = Assert.Throws<InvalidOperationException>(() => occ.AttachConfirmedWalkIn(host, teacher, ConfirmedAt));

        Assert.Equal("act.subject_already_holds_role", ex.Message);
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
