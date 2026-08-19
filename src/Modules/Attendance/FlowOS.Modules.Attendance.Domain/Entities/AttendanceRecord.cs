// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Attendance.Domain.Entities;

public sealed class AttendanceRecord : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _events = [];

    public AttendanceId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public BookingId BookingId { get; private set; }
    public AttendanceStatus Status { get; private set; } = AttendanceStatus.Pending;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private AttendanceRecord() { }

    private AttendanceRecord(AttendanceId id, TenantId tenantId, BookingId bookingId)
    {
        Id = id;
        TenantId = tenantId;
        BookingId = bookingId;
    }

    public static AttendanceRecord Create(TenantId tenantId, BookingId bookingId)
        => new(AttendanceId.New(), tenantId, bookingId);

    public bool MarkPresent()
    {
        if (Status == AttendanceStatus.Present) return false;
        if (Status == AttendanceStatus.NoShow) throw new InvalidOperationException("attendance.invalid_state_transition");
        Status = AttendanceStatus.Present;
        _events.Add(new AttendanceMarked(TenantId, Id, BookingId, DateTimeOffset.UtcNow, Status));
        return true;
    }

    public bool MarkNoShow()
    {
        if (Status == AttendanceStatus.NoShow) return false;
        if (Status == AttendanceStatus.Present) throw new InvalidOperationException("attendance.invalid_state_transition");
        Status = AttendanceStatus.NoShow;
        _events.Add(new AttendanceMarked(TenantId, Id, BookingId, DateTimeOffset.UtcNow, Status));
        return true;
    }
}
