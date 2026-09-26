using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// The real counts run DB-side in ActOccurrenceRepository.Count{Conducted,Attended}BySubjectAsync;
// the EF translation + cross-tenant summing is proved at the integration level. Here we build
// ActOccurrence sets by hand and assert the filtering predicate the repo keys on — sealed-only,
// role filter, Present-only, one-per-occurrence.
public sealed class ConductedAttendedCountFilterTests
{
    private static TrustSubjectRef Subject() => TrustSubjectRef.From(PlatformActorId.New());

    // DEC-147 — the conduct methods take the acting person; with no conductor named, the host conducts.
    private static TrustSubjectRef HostOf(ActOccurrence occurrence) => occurrence.Parts.First(p => p.Role == ActRole.Host).Subject!.Value;

    // Mirrors ActOccurrenceRepository.CountConductedBySubjectAsync.
    private static int CountConducted(IEnumerable<ActOccurrence> set, TrustSubjectRef subject)
        => set.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)));

    // Mirrors ActOccurrenceRepository.CountAttendedBySubjectAsync.
    private static int CountAttended(IEnumerable<ActOccurrence> set, TrustSubjectRef subject)
        => set.Count(o => o.Status == OccurrenceStatus.Sealed
            && o.Parts.Any(p => p.Subject == subject
                && p.Fulfilment == PartFulfilment.Present
                && p.Role == ActRole.Student));

    [Fact]
    public void Conducted_CountsSealedTeacherAndHostParts_ExcludesOpenAndStudent()
    {
        var teacher = Subject();
        var host = Subject();
        var student = Subject();

        var sealed1 = Sealed(host, teacher, student);                 // teacher=T, host=H
        var sealed2 = Sealed(Subject(), Subject(), Subject());        // unrelated subjects
        var open = Open(host, teacher, student);                      // not sealed → excluded

        var set = new[] { sealed1, sealed2, open };

        Assert.Equal(1, CountConducted(set, teacher)); // teacher in #1 only; #3 is open
        Assert.Equal(1, CountConducted(set, host));    // host of #1
        Assert.Equal(0, CountConducted(set, student)); // student role never counts as conducted
    }

    [Fact]
    public void Attended_CountsSealedStudentParts_ExcludesOpenTeacherHostAndNotFulfilled()
    {
        var host = Subject();
        var teacher = Subject();
        var student = Subject();
        var absentStudent = Subject();

        var sealedWithStudent = SealedWithAbsent(host, teacher, student, absentStudent);
        var openWithStudent = Open(host, teacher, student); // not sealed → excluded

        var set = new[] { sealedWithStudent, openWithStudent };

        Assert.Equal(1, CountAttended(set, student));        // present + sealed
        Assert.Equal(0, CountAttended(set, absentStudent));  // recorded NotFulfilled → excluded
        Assert.Equal(0, CountAttended(set, teacher));        // teacher role never counts as attended
        Assert.Equal(0, CountAttended(set, host));
    }

    [Fact]
    public void Counts_AreOnePerOccurrence_NotPerPart()
    {
        var teacher = Subject();
        var host = Subject();
        var studentA = Subject();
        var studentB = Subject();

        // One sealed occurrence with two student parts — each subject is counted once for that occurrence.
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(studentA, host, CommitKind.Booked);
        occ.RecordStudentPresent(studentB, host, CommitKind.Booked);
        occ.SealOnTimeout(new AlwaysAssembled());

        var set = new[] { occ };
        Assert.Equal(1, CountConducted(set, teacher));
        Assert.Equal(1, CountAttended(set, studentA));
        Assert.Equal(1, CountAttended(set, studentB));
    }

    private static ActOccurrence Open(TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        return occ;
    }

    private static ActOccurrence Sealed(TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student)
    {
        var occ = Open(host, teacher, student);
        occ.SealOnTimeout(new AlwaysAssembled());
        return occ;
    }

    private static ActOccurrence SealedWithAbsent(TrustSubjectRef host, TrustSubjectRef teacher, TrustSubjectRef student, TrustSubjectRef absent)
    {
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.RecordPartNotFulfilled(HostOf(occ), ActRole.Student, absent);
        occ.SealOnTimeout(new AlwaysAssembled());
        return occ;
    }

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence _) => new PresenceProofResult.Assembled();
    }
}
