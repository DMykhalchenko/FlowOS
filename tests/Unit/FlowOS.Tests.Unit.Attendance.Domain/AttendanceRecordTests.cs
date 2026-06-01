using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Attendance.Domain;

public sealed class AttendanceRecordTests
{
    [Fact] public void MarkPresent_IsIdempotentOnRepeat() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New()); Assert.True(r.MarkPresent()); Assert.False(r.MarkPresent()); Assert.Single(r.DomainEvents.OfType<AttendanceMarked>()); }
    [Fact] public void MarkNoShow_AfterPresent_Throws() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New()); r.MarkPresent(); var ex = Assert.Throws<InvalidOperationException>(() => r.MarkNoShow()); Assert.Equal("attendance.invalid_state_transition", ex.Message); }
    [Fact] public void MarkPresent_AfterNoShow_Throws() { var r = AttendanceRecord.Create(TenantId.New(), BookingId.New()); r.MarkNoShow(); var ex = Assert.Throws<InvalidOperationException>(() => r.MarkPresent()); Assert.Equal("attendance.invalid_state_transition", ex.Message); }
}
