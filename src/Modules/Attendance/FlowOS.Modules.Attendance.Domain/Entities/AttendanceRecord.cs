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
    public ClientId ClientId { get; private set; }
    public AttendanceStatus Status { get; private set; } = AttendanceStatus.Pending;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    // Required by EF Core for materialization.
    private AttendanceRecord() { }

    private AttendanceRecord(AttendanceId id, TenantId tenantId, BookingId bookingId, ClientId clientId)
    {
        Id = id;
        TenantId = tenantId;
        BookingId = bookingId;
        ClientId = clientId;
    }

    // #4639 — the record is about a booking, but the booking is not who an export files it under.
    // ClientId is supplied by the caller (who already knows it from the booking) rather than resolved
    // here, the same reason BookingCreated names the client instead of Attendance reaching into Booking.
    public static AttendanceRecord Create(TenantId tenantId, BookingId bookingId, ClientId clientId)
        => new(AttendanceId.New(), tenantId, bookingId, clientId);

    public bool MarkPresent()
    {
        if (Status == AttendanceStatus.Present) return false;
        if (Status == AttendanceStatus.NoShow) throw new InvalidOperationException("attendance.invalid_state_transition");
        Status = AttendanceStatus.Present;
        _events.Add(new AttendanceMarked(TenantId, Id, BookingId, ClientId, DateTimeOffset.UtcNow, Status));
        return true;
    }

    public bool MarkNoShow()
    {
        if (Status == AttendanceStatus.NoShow) return false;
        if (Status == AttendanceStatus.Present) throw new InvalidOperationException("attendance.invalid_state_transition");
        Status = AttendanceStatus.NoShow;
        _events.Add(new AttendanceMarked(TenantId, Id, BookingId, ClientId, DateTimeOffset.UtcNow, Status));
        return true;
    }
}
