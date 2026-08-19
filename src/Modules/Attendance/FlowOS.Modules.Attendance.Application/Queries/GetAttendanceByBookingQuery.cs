// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

public sealed record GetAttendanceByBookingQuery(TenantId TenantId, BookingId BookingId);

public sealed class GetAttendanceByBookingQueryHandler
{
    private readonly IAttendanceRepository _repository;

    public GetAttendanceByBookingQueryHandler(IAttendanceRepository repository) => _repository = repository;

    public async Task<AttendanceDto?> HandleAsync(GetAttendanceByBookingQuery query, CancellationToken cancellationToken)
    {
        var record = await _repository.FindByBookingAsync(query.TenantId, query.BookingId, cancellationToken).ConfigureAwait(false);
        return record is null ? null : AttendanceDto.From(record);
    }
}
