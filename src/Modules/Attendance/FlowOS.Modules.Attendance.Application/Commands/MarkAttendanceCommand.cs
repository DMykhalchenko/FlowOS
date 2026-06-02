using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public enum AttendanceMark { Present, NoShow }

public sealed record MarkAttendanceCommand(TenantId TenantId, BookingId BookingId, AttendanceMark Mark);

public sealed class MarkAttendanceHandler
{
    private readonly IAttendanceRepository _repository;

    public MarkAttendanceHandler(IAttendanceRepository repository) => _repository = repository;

    public async Task<AttendanceDto> HandleAsync(MarkAttendanceCommand command, CancellationToken cancellationToken)
    {
        var record = await _repository.FindByBookingAsync(command.TenantId, command.BookingId, cancellationToken).ConfigureAwait(false);

        if (record is null)
        {
            record = AttendanceRecord.Create(command.TenantId, command.BookingId);
            await _repository.AddAsync(record, cancellationToken).ConfigureAwait(false);
        }

        _ = command.Mark switch
        {
            AttendanceMark.Present => record.MarkPresent(),
            AttendanceMark.NoShow => record.MarkNoShow(),
            _ => throw new InvalidOperationException("attendance.unknown_mark")
        };

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return AttendanceDto.From(record);
    }
}
