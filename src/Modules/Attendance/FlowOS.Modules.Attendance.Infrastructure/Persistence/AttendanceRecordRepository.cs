// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class AttendanceRecordRepository : IAttendanceRepository
{
    private readonly AttendanceDbContext _db;

    public AttendanceRecordRepository(AttendanceDbContext db) => _db = db;

    public Task<AttendanceRecord?> FindByBookingAsync(TenantId tenantId, BookingId bookingId, CancellationToken cancellationToken)
        => _db.AttendanceRecords.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.BookingId == bookingId, cancellationToken);

    public Task AddAsync(AttendanceRecord record, CancellationToken cancellationToken)
    {
        _db.AttendanceRecords.Add(record);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
