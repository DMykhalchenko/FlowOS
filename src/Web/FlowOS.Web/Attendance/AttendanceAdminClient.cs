using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Attendance;

public interface IAttendanceAdminClient
{
    Task<AttendanceAdminResult> GetByBookingAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken);

    Task<AttendanceAdminResult> MarkAsync(Guid tenantId, Guid bookingId, AttendanceMark mark, CancellationToken cancellationToken);
}

public sealed class AttendanceAdminClient : IAttendanceAdminClient
{
    private readonly GetAttendanceByBookingQueryHandler _getByBooking;
    private readonly MarkAttendanceHandler _markAttendance;

    public AttendanceAdminClient(
        GetAttendanceByBookingQueryHandler getByBooking,
        MarkAttendanceHandler markAttendance)
    {
        _getByBooking = getByBooking;
        _markAttendance = markAttendance;
    }

    public async Task<AttendanceAdminResult> GetByBookingAsync(
        Guid tenantId,
        Guid bookingId,
        CancellationToken cancellationToken)
    {
        var record = await _getByBooking.HandleAsync(
            new GetAttendanceByBookingQuery(new TenantId(tenantId), new BookingId(bookingId)),
            cancellationToken).ConfigureAwait(false);

        return record is null
            ? AttendanceAdminResult.NotFound()
            : AttendanceAdminResult.Success(record);
    }

    public async Task<AttendanceAdminResult> MarkAsync(
        Guid tenantId,
        Guid bookingId,
        AttendanceMark mark,
        CancellationToken cancellationToken)
    {
        try
        {
            var record = await _markAttendance.HandleAsync(
                new MarkAttendanceCommand(new TenantId(tenantId), new BookingId(bookingId), mark),
                cancellationToken).ConfigureAwait(false);

            return AttendanceAdminResult.Success(record);
        }
        catch (InvalidOperationException ex) when (ex.Message == "attendance.invalid_state_transition")
        {
            return AttendanceAdminResult.AlreadyMarked();
        }
    }
}

public sealed record AttendanceAdminResult(
    AttendanceAdminResultKind Kind,
    AttendanceDto? Record = null)
{
    public static AttendanceAdminResult Success(AttendanceDto record) =>
        new(AttendanceAdminResultKind.Success, record);

    public static AttendanceAdminResult NotFound() =>
        new(AttendanceAdminResultKind.NotFound);

    public static AttendanceAdminResult AlreadyMarked() =>
        new(AttendanceAdminResultKind.AlreadyMarked);
}

public enum AttendanceAdminResultKind
{
    Success,
    NotFound,
    AlreadyMarked
}
