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

    // #2277 — the host-initiated Seal trigger (DEC-059 variant C, entry point 1). Resolves the slot's
    // occurrence and seals it; friendly results for every non-success case instead of a raw exception.
    Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed class AttendanceAdminClient : IAttendanceAdminClient
{
    private readonly GetAttendanceByBookingQueryHandler _getByBooking;
    private readonly MarkAttendanceHandler _markAttendance;
    private readonly OpenActOccurrenceHandler _openOccurrence;
    private readonly GetEventDetailHandler _eventDetail;
    private readonly FindOccurrenceBySlotQueryHandler _findBySlot;
    private readonly SealActOccurrenceHandler _sealOccurrence;

    public AttendanceAdminClient(
        GetAttendanceByBookingQueryHandler getByBooking,
        MarkAttendanceHandler markAttendance,
        OpenActOccurrenceHandler openOccurrence,
        GetEventDetailHandler eventDetail,
        FindOccurrenceBySlotQueryHandler findBySlot,
        SealActOccurrenceHandler sealOccurrence)
    {
        _getByBooking = getByBooking;
        _markAttendance = markAttendance;
        _openOccurrence = openOccurrence;
        _eventDetail = eventDetail;
        _findBySlot = findBySlot;
        _sealOccurrence = sealOccurrence;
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

    public async Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var occurrenceId = await _findBySlot
            .HandleAsync(new FindOccurrenceBySlotQuery(new TenantId(tenantId), new SlotId(slotId)), cancellationToken)
            .ConfigureAwait(false);
        if (occurrenceId is null)
            return SealOccurrenceResult.NotOpen();

        try
        {
            await _sealOccurrence.HandleAsync(
                new SealActOccurrenceCommand(new TenantId(tenantId), new ActOccurrenceId(occurrenceId.Value)),
                cancellationToken).ConfigureAwait(false);

            return SealOccurrenceResult.Sealed();
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_sealed")
        {
            return SealOccurrenceResult.AlreadySealed();
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.cannot_seal_with_pending_parts")
        {
            return SealOccurrenceResult.HasPendingParts();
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

public sealed record SealOccurrenceResult(SealOccurrenceResultKind Kind)
{
    public static SealOccurrenceResult Sealed() => new(SealOccurrenceResultKind.Sealed);
    public static SealOccurrenceResult AlreadySealed() => new(SealOccurrenceResultKind.AlreadySealed);
    public static SealOccurrenceResult NotOpen() => new(SealOccurrenceResultKind.NotOpen);
    public static SealOccurrenceResult HasPendingParts() => new(SealOccurrenceResultKind.HasPendingParts);
}

public enum SealOccurrenceResultKind
{
    Sealed,
    AlreadySealed,
    NotOpen,
    HasPendingParts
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
