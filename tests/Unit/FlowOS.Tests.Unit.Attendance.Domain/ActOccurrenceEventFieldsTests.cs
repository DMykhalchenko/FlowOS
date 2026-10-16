using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

// D24-A0-4 — the events name who a subscriber should address and which class a mark belongs to, so the inbox does not
// have to ask Scheduling or guess the occurrence from a booking.
public sealed class ActOccurrenceEventFieldsTests
{
    private static TrustSubjectRef ASubject() => TrustSubjectRef.From(PlatformActorId.New());

    [Fact]
    public void OpenOnSchedule_NamesTheConductorOnTheEvent()
    {
        var teacher = ASubject();

        var occ = ActOccurrence.OpenOnSchedule(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow, conductor: teacher);

        Assert.Equal(teacher, Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>()).Conductor);
    }

    [Fact]
    public void Open_NamesTheConductorOnTheEvent()
    {
        var teacher = ASubject();

        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow, conductor: teacher);

        Assert.Equal(teacher, Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>()).Conductor);
    }

    [Fact]
    public void WithNoConductor_TheEventNamesNobody_TheHostConducts()
    {
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow);

        Assert.Null(Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>()).Conductor);
    }

    [Fact]
    public void ThePresentStudentsRepublishedOnSeal_CarryTheOccurrence()
    {
        var host = ASubject();
        var student = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), host, DateTimeOffset.UtcNow);
        occ.ExpectPart(ActRole.Student, student);
        occ.RecordStudentPresent(student, host, CommitKind.Booked);
        occ.ClearDomainEvents();

        occ.Seal(host, new AlwaysAssembledProof());

        var marked = Assert.Single(occ.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(occ.Id, marked.OccurrenceId);
    }

    [Fact]
    public void APerBookingMark_KnowsNoOccurrence()
    {
        var record = AttendanceRecord.Create(TenantId.New(), new BookingId(Guid.NewGuid()), new ClientId(Guid.NewGuid()));

        record.MarkPresent();

        Assert.Null(Assert.Single(record.DomainEvents.OfType<AttendanceMarked>()).OccurrenceId);
    }

    [Fact]
    public void AnEventWrittenBeforeTheFields_StillDeserialises_WithNothingNamed()
    {
        var opened = JsonSerializer.Deserialize<ActOccurrenceOpened>(JsonSerializer.Serialize(new
        {
            OccurrenceId = ActOccurrenceId.New(),
            SlotId = SlotId.New(),
            TenantId = TenantId.New(),
            ExpectedEndAt = DateTimeOffset.UtcNow,
            OccurredAtUtc = DateTimeOffset.UtcNow,
        }));
        var marked = JsonSerializer.Deserialize<AttendanceMarked>(JsonSerializer.Serialize(new
        {
            TenantId = TenantId.New(),
            AttendanceId = AttendanceId.New(),
            BookingId = new BookingId(Guid.NewGuid()),
            ClientId = new ClientId(Guid.NewGuid()),
            OccurredAtUtc = DateTimeOffset.UtcNow,
            Status = AttendanceStatus.Present,
        }));

        Assert.NotNull(opened);
        Assert.Null(opened.Conductor);
        Assert.NotNull(marked);
        Assert.Null(marked.OccurrenceId);
    }

    [Fact]
    public void TheNamedFields_SurviveTheOutboxRoundTrip()
    {
        var teacher = ASubject();
        var occ = ActOccurrence.Open(TenantId.New(), SlotId.New(), ASubject(), DateTimeOffset.UtcNow, conductor: teacher);
        var opened = Assert.Single(occ.DomainEvents.OfType<ActOccurrenceOpened>());

        var back = JsonSerializer.Deserialize<ActOccurrenceOpened>(JsonSerializer.Serialize(opened));

        Assert.NotNull(back);
        Assert.Equal(teacher, back.Conductor);
    }

    private sealed class AlwaysAssembledProof : IPresenceProof
    {
        public PresenceProofResult TryAssemble(ActOccurrence occurrence) => new PresenceProofResult.Assembled();
    }
}
