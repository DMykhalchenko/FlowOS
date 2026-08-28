using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

public sealed class AttendanceRecordTests
{
    private static ClientId AClient() => new(Guid.NewGuid());

    [Fact] public void MarkPresent_IsIdempotentOnRepeat() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New(), AClient()); Assert.True(r.MarkPresent()); Assert.False(r.MarkPresent()); Assert.Single(r.DomainEvents.OfType<AttendanceMarked>()); }
    [Fact] public void MarkNoShow_AfterPresent_Throws() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New(), AClient()); r.MarkPresent(); var ex = Assert.Throws<InvalidOperationException>(() => r.MarkNoShow()); Assert.Equal("attendance.invalid_state_transition", ex.Message); }
    [Fact] public void MarkPresent_AfterNoShow_Throws() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New(), AClient()); r.MarkNoShow(); var ex = Assert.Throws<InvalidOperationException>(() => r.MarkPresent()); Assert.Equal("attendance.invalid_state_transition", ex.Message); }

    // #4639 — the event names who the record is about, so an export can file it.
    [Fact]
    public void MarkPresent_RaisesAttendanceMarked_CarryingTheClient()
    {
        var client = AClient();
        var r = AttendanceRecord.Create(TenantId.New(), BookingId.New(), client);
        r.MarkPresent();

        var raised = Assert.Single(r.DomainEvents.OfType<AttendanceMarked>());
        Assert.Equal(client, raised.ClientId);
    }
}
