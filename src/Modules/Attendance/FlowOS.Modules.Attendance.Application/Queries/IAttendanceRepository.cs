// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

public interface IAttendanceRepository
{
    Task<AttendanceRecord?> FindByBookingAsync(TenantId tenantId, BookingId bookingId, CancellationToken cancellationToken);
    Task AddAsync(AttendanceRecord record, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
