using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Attendance;

public interface IAttendanceAdminClient
{
    Task<AttendanceAdminResult> GetByBookingAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken);

    Task<AttendanceAdminResult> MarkAsync(Guid tenantId, Guid bookingId, AttendanceMark mark, CancellationToken cancellationToken);

    // #2276 — the host-initiated ActOccurrence Open trigger (mirrors DEC-059's host-initiated Seal
    // trigger). Resolves the slot's Discipline (#2093) via Scheduling and denormalizes it onto the
    // new occurrence. Idempotent-safe: an already-open occurrence returns AlreadyOpen, not an error.
    Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken cancellationToken);
}

public sealed class AttendanceAdminClient : IAttendanceAdminClient
{
    private readonly GetAttendanceByBookingQueryHandler _getByBooking;
    private readonly MarkAttendanceHandler _markAttendance;
    private readonly OpenActOccurrenceHandler _openOccurrence;
    private readonly GetEventDetailHandler _eventDetail;

    public AttendanceAdminClient(
        GetAttendanceByBookingQueryHandler getByBooking,
        MarkAttendanceHandler markAttendance,
        OpenActOccurrenceHandler openOccurrence,
        GetEventDetailHandler eventDetail)
    {
        _getByBooking = getByBooking;
        _markAttendance = markAttendance;
        _openOccurrence = openOccurrence;
        _eventDetail = eventDetail;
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

    public async Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(
        Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken cancellationToken)
    {
        var detail = await _eventDetail
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (detail is null)
            return OpenOccurrenceResult.SlotNotFound();

        var hostSubject = TrustSubjectRef.From(new PlatformActorId(hostActorId));

        try
        {
            var result = await _openOccurrence.HandleAsync(
                new OpenActOccurrenceCommand(new TenantId(tenantId), new SlotId(slotId), hostSubject, detail.Discipline),
                cancellationToken).ConfigureAwait(false);

            return OpenOccurrenceResult.Opened(result.OccurrenceId);
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_open")
        {
            return OpenOccurrenceResult.AlreadyOpen();
        }
    }
}

public sealed record OpenOccurrenceResult(OpenOccurrenceResultKind Kind, Guid? OccurrenceId = null)
{
    public static OpenOccurrenceResult Opened(Guid occurrenceId) => new(OpenOccurrenceResultKind.Opened, occurrenceId);
    public static OpenOccurrenceResult AlreadyOpen() => new(OpenOccurrenceResultKind.AlreadyOpen);
    public static OpenOccurrenceResult SlotNotFound() => new(OpenOccurrenceResultKind.SlotNotFound);
}

public enum OpenOccurrenceResultKind
{
    Opened,
    AlreadyOpen,
    SlotNotFound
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
