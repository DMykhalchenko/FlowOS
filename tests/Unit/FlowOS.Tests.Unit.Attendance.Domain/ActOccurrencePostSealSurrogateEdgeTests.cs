// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// INV-ACT-002 (#8651): a post-seal presence change raises no trust edge from or to a tenant-local surrogate.
public sealed class ActOccurrencePostSealSurrogateEdgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 26, 12, 0, 0, TimeSpan.Zero);

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private static TrustSubjectRef ASurrogate() => TrustSubjectRef.From(TenantId.New(), new ClientId(Guid.NewGuid()));

    private sealed class AlwaysAssembled : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }

    private static void AssertEveryEdgeIsPlatformRooted(ActOccurrence occ)
    {
        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.NotEmpty(edges);
        Assert.True(
            edges.All(e => e.From.IsPlatformRooted && e.To.IsPlatformRooted),
            "an edge touched a tenant-local surrogate: "
            + string.Join(", ", edges.Where(e => !e.From.IsPlatformRooted || !e.To.IsPlatformRooted)
                .Select(e => $"{e.From.Kind}:{e.From.Opaque} -> {e.To.Kind}:{e.To.Opaque}")));
    }

    [Fact]
    public void Control_Seal_RaisesNoEdgeFromASurrogateStudent()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now.AddHours(1));
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(ASurrogate(), host, CommitKind.Booked);
        occ.RecordStudentPresent(ASubject(), host, CommitKind.Booked);

        occ.Seal(host, new AlwaysAssembled());

        AssertEveryEdgeIsPlatformRooted(occ);
    }

    [Fact]
    public void ATeacherSelfAttestingAfterTheSeal_RaisesNoEdgeFromASurrogateStudent()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now);
        occ.ExpectPart(ActRole.Teacher, teacher);
        occ.RecordStudentPresent(ASurrogate(), host, CommitKind.Booked);
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(new AlwaysAssembled());
        occ.ClearDomainEvents();

        occ.SelfAttestAfterSeal(teacher, new AlwaysAssembled(), Now.AddHours(30));

        Assert.Contains(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>(), e => e.From == teacher && e.To == host);
        AssertEveryEdgeIsPlatformRooted(occ);
    }

    [Fact]
    public void AHostConfirmingAfterTheSeal_RaisesNoEdgeFromASurrogateStudent()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), host, Now);
        occ.RecordTeacherPresent(teacher, host);
        occ.RecordStudentPresent(ASurrogate(), host, CommitKind.Booked);
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(new AlwaysAssembled());
        occ.ClearDomainEvents();

        occ.SelfAttestAfterSeal(host, new AlwaysAssembled(), Now.AddHours(30));

        Assert.Contains(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>(), e => e.From == teacher && e.To == host);
        AssertEveryEdgeIsPlatformRooted(occ);
    }

    [Fact]
    public void ASurrogateStudentJoiningAfterTheSeal_RaisesNoEdge()
    {
        var host = ASubject();
        var teacher = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now);
        occ.RecordTeacherPresent(teacher, host);
        occ.Seal(host, new AlwaysAssembled());
        occ.ClearDomainEvents();

        occ.JoinBySelfAttest(ASurrogate(), new AlwaysAssembled(), Now.AddHours(1));

        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }

    [Fact]
    public void Control_APlatformStudentJoiningAfterTheSeal_RaisesTheirEdges()
    {
        var host = ASubject();
        var teacher = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now);
        occ.RecordTeacherPresent(teacher, host);
        occ.Seal(host, new AlwaysAssembled());
        occ.ClearDomainEvents();

        occ.JoinBySelfAttest(student, new AlwaysAssembled(), Now.AddHours(1));

        var edges = occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();
        Assert.Contains(edges, e => e.From == student && e.To == teacher);
        Assert.Contains(edges, e => e.From == student && e.To == host);
    }

    [Fact]
    public void ASurrogateStudentSelfAttestingAfterTheSeal_RaisesNoEdge()
    {
        var host = ASubject();
        var teacher = ASubject();
        var surrogate = ASurrogate();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, Now);
        occ.RecordTeacherPresent(teacher, host);
        occ.ExpectPart(ActRole.Student, surrogate);
        occ.ResolvePendingPartsAsNotFulfilled();
        occ.SealOnTimeout(new AlwaysAssembled());
        occ.ClearDomainEvents();

        occ.SelfAttestAfterSeal(surrogate, new AlwaysAssembled(), Now.AddHours(30));

        Assert.Empty(occ.DomainEvents.OfType<TrustEdgeEligibilityRaised>());
    }
}
