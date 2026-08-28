// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public enum AttendanceMark { Present, NoShow }

public sealed record MarkAttendanceCommand(
    TenantId TenantId,
    BookingId BookingId,
    ClientId ClientId,
    AttendanceMark Mark,
    Guid? MembershipId = null);

public sealed class MarkAttendanceHandler
{
    private readonly IAttendanceRepository _repository;
    private readonly IMembershipConsumePort? _membershipConsume;

    public MarkAttendanceHandler(IAttendanceRepository repository, IMembershipConsumePort? membershipConsume = null)
    {
        _repository = repository;
        _membershipConsume = membershipConsume;
    }

    public async Task<AttendanceDto> HandleAsync(MarkAttendanceCommand command, CancellationToken cancellationToken)
    {
        var record = await _repository.FindByBookingAsync(command.TenantId, command.BookingId, cancellationToken).ConfigureAwait(false);

        if (record is null)
        {
            record = AttendanceRecord.Create(command.TenantId, command.BookingId, command.ClientId);
            await _repository.AddAsync(record, cancellationToken).ConfigureAwait(false);
        }

        var marked = command.Mark switch
        {
            AttendanceMark.Present => record.MarkPresent(),
            AttendanceMark.NoShow => record.MarkNoShow(),
            _ => throw new InvalidOperationException("attendance.unknown_mark")
        };

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (marked && command.Mark == AttendanceMark.Present
            && command.MembershipId.HasValue
            && _membershipConsume is not null)
        {
            await _membershipConsume.ConsumeVisitAsync(
                command.TenantId,
                command.MembershipId.Value,
                record.Id.Value,
                command.BookingId.Value,
                cancellationToken).ConfigureAwait(false);
        }

        return AttendanceDto.From(record);
    }
}
