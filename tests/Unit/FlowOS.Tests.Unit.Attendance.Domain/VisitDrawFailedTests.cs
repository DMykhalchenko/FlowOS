using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// #8656 — the seal is durable before the visits are drawn, so a draw that failed is recorded on the sealed occurrence.
public sealed class VisitDrawFailedTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ASealedOccurrence_RecordsTheFailedDraw_WithEveryIdNeededToRepairIt()
    {
        var tenant = TenantId.New();
        var occurrence = Sealed(tenant);
        var attendanceId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();

        occurrence.RecordVisitDrawFailed(attendanceId, membershipId, "membership.expired", Now);

        var failed = Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>());
        Assert.Equal(occurrence.Id, failed.OccurrenceId);
        Assert.Equal(occurrence.SlotId, failed.SlotId);
        Assert.Equal(tenant, failed.TenantId);
        Assert.Equal(attendanceId, failed.AttendanceId);
        Assert.Equal(membershipId, failed.MembershipId);
        Assert.Equal("membership.expired", failed.ReasonCode);
        Assert.Equal(Now, failed.OccurredAtUtc);
    }

    [Fact]
    public void AnOccurrenceThatIsNotSealed_CannotRecordAFailedDraw()
    {
        var occurrence = ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => occurrence.RecordVisitDrawFailed(Guid.NewGuid(), Guid.NewGuid(), "membership.expired", Now));
        Assert.Equal("act.occurrence_not_sealed", ex.Message);
    }

    [Fact]
    public void AFailedDraw_NeedsAReason()
    {
        var occurrence = Sealed(TenantId.New());

        Assert.Throws<ArgumentException>(() => occurrence.RecordVisitDrawFailed(Guid.NewGuid(), Guid.NewGuid(), " ", Now));
    }

    // #14057 — a class with no studio draws its teacher's own abonement, so a refused draw is recorded there too.
    [Fact]
    public void AStudioLessOccurrence_RecordsTheTeachersFailedDraw_WithNoTenant()
    {
        var occurrence = ActOccurrence.Open(null, SlotId.New(), ASubject(), Now);
        occurrence.SealOnTimeout(new AlwaysAssembles());
        occurrence.ClearDomainEvents();

        occurrence.RecordVisitDrawFailed(Guid.NewGuid(), Guid.NewGuid(), "membership.expired", Now, teachersAbonement: true);

        var failed = Assert.Single(occurrence.DomainEvents.OfType<VisitDrawFailed>());
        Assert.Null(failed.TenantId);
        Assert.True(failed.TeachersAbonement);
    }

    private static ActOccurrence Sealed(TenantId tenant)
    {
        var occurrence = ActOccurrence.Open(tenant, SlotId.New(), ASubject(), Now);
        occurrence.SealOnTimeout(new AlwaysAssembles());
        return occurrence;
    }

    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    private sealed class AlwaysAssembles : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
