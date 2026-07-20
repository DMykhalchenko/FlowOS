using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.CRM;

namespace FlowOS.Web.Attendance;

public interface IAttendanceAdminClient
{
    Task<AttendanceAdminResult> GetByBookingAsync(Guid tenantId, Guid bookingId, CancellationToken cancellationToken);

    Task<AttendanceAdminResult> MarkAsync(Guid tenantId, Guid bookingId, AttendanceMark mark, CancellationToken cancellationToken);

    // #2276 — the host-initiated ActOccurrence Open trigger (mirrors DEC-059's host-initiated Seal
    // trigger). Resolves the slot's Discipline (#2093) via Scheduling and denormalizes it onto the
    // new occurrence. Idempotent-safe: an already-open occurrence returns AlreadyOpen, not an error.
    // #2278 — also pre-populates the roster: a hired teacher distinct from the host, and every
    // confirmed, platform-linked booking, as Pending parts.
    Task<OpenOccurrenceResult> OpenOccurrenceForSlotAsync(Guid tenantId, Guid slotId, Guid hostActorId, CancellationToken cancellationToken);

    // #2277 — the host-initiated Seal trigger (DEC-059 variant C, entry point 1). Resolves the slot's
    // occurrence and seals it; friendly results for every non-success case instead of a raw exception.
    Task<SealOccurrenceResult> SealOccurrenceForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken);

    // #2278 — the roster-confirm surface (ClassConductSheet): host/teacher/student rows joined from
    // the occurrence's parts, booking roster, and instructor/client display names.
    Task<RosterDto> GetRosterForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken);

    Task<RosterActionResult> RecordStudentPresentAsync(Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken);
    Task<RosterActionResult> RecordTeacherPresentAsync(Guid tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken cancellationToken);
    Task<RosterActionResult> RecordPartNotFulfilledAsync(Guid tenantId, Guid occurrenceId, ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, CancellationToken cancellationToken);
}

public sealed class AttendanceAdminClient : IAttendanceAdminClient
{
    private readonly GetAttendanceByBookingQueryHandler _getByBooking;
    private readonly MarkAttendanceHandler _markAttendance;
    private readonly OpenActOccurrenceHandler _openOccurrence;
    private readonly GetEventDetailHandler _eventDetail;
    private readonly FindOccurrenceBySlotQueryHandler _findBySlot;
    private readonly SealActOccurrenceHandler _sealOccurrence;
    private readonly GetActOccurrenceQueryHandler _getOccurrence;
    private readonly RecordStudentPresentHandler _recordStudentPresent;
    private readonly RecordTeacherPresentHandler _recordTeacherPresent;
    private readonly RecordPartNotFulfilledHandler _recordNotFulfilled;
    private readonly IBookingAdminClient _bookingClient;
    private readonly ICrmAdminClient _crmClient;
    // #3104 — read the booking to learn which membership admitted it. IBookingAdminClient has no
    // by-id read, and this class already composes Application handlers directly, so this follows the
    // shape that is here rather than widening an interface every fake would have to grow a member for.
    private readonly GetBookingByIdQueryHandler _getBookingById;

    public AttendanceAdminClient(
        GetAttendanceByBookingQueryHandler getByBooking,
        MarkAttendanceHandler markAttendance,
        OpenActOccurrenceHandler openOccurrence,
        GetEventDetailHandler eventDetail,
        FindOccurrenceBySlotQueryHandler findBySlot,
        SealActOccurrenceHandler sealOccurrence,
        GetActOccurrenceQueryHandler getOccurrence,
        RecordStudentPresentHandler recordStudentPresent,
        RecordTeacherPresentHandler recordTeacherPresent,
        RecordPartNotFulfilledHandler recordNotFulfilled,
        IBookingAdminClient bookingClient,
        ICrmAdminClient crmClient,
        GetBookingByIdQueryHandler getBookingById)
    {
        _getBookingById = getBookingById;
        _getByBooking = getByBooking;
        _markAttendance = markAttendance;
        _openOccurrence = openOccurrence;
        _eventDetail = eventDetail;
        _findBySlot = findBySlot;
        _sealOccurrence = sealOccurrence;
        _getOccurrence = getOccurrence;
        _recordStudentPresent = recordStudentPresent;
        _recordTeacherPresent = recordTeacherPresent;
        _recordNotFulfilled = recordNotFulfilled;
        _bookingClient = bookingClient;
        _crmClient = crmClient;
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
            // #3104 — spend the membership the booking RECORDED, never one resolved afresh here. See
            // BookingDto.MembershipId: a second resolve at attendance time can pick a different
            // membership than the one that admitted the person, and a test asserting "the balance fell
            // by one" cannot tell the two apart. A null booking or a null MembershipId consumes nothing.
            var booking = await _getBookingById.HandleAsync(
                new GetBookingByIdQuery(
                    new TenantId(tenantId),
                    new FlowOS.Modules.Booking.Domain.ValueObjects.BookingId(bookingId)),
                cancellationToken).ConfigureAwait(false);

            var record = await _markAttendance.HandleAsync(
                new MarkAttendanceCommand(
                    new TenantId(tenantId), new BookingId(bookingId), mark, booking?.MembershipId),
                cancellationToken).ConfigureAwait(false);

            return AttendanceAdminResult.Success(record);
        }
        catch (InvalidOperationException ex) when (ex.Message == "attendance.invalid_state_transition")
        {
            return AttendanceAdminResult.AlreadyMarked();
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return AttendanceAdminResult.Refused(ex.Message);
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

        // A named hired teacher distinct from the host is expected separately; a host teaching their
        // own class already holds the Host part laid by Open().
        TrustSubjectRef? expectedTeacher = detail.InstructorActorId is { } instructorActorId && instructorActorId != hostActorId
            ? TrustSubjectRef.From(new PlatformActorId(instructorActorId))
            : null;

        var roster = await ResolveConfirmedLinkedStudentsAsync(new TenantId(tenantId), slotId, cancellationToken).ConfigureAwait(false);
        var expectedStudents = roster
            .Select(r => TrustSubjectRef.From(new PlatformActorId(r.ActorId)))
            .Where(s => s != hostSubject && s != expectedTeacher)
            .Distinct()
            .ToList();

        try
        {
            var result = await _openOccurrence.HandleAsync(
                // #3087 — the slot's own end time, resolved here because Attendance may not read Scheduling's clock.
                new OpenActOccurrenceCommand(new TenantId(tenantId), new SlotId(slotId), hostSubject, detail.EndUtc, detail.Discipline, expectedTeacher, expectedStudents),
                cancellationToken).ConfigureAwait(false);

            return OpenOccurrenceResult.Opened(result.OccurrenceId);
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_open")
        {
            return OpenOccurrenceResult.AlreadyOpen();
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return OpenOccurrenceResult.Refused(ex.Message);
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
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return SealOccurrenceResult.Refused(ex.Message);
        }
    }

    public async Task<RosterDto> GetRosterForSlotAsync(Guid tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var tenant = new TenantId(tenantId);

        var detail = await _eventDetail.HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (detail is null)
            return new RosterDto(RosterStateKind.NotOpen, null, []);

        var occurrenceId = await _findBySlot.HandleAsync(new FindOccurrenceBySlotQuery(tenant, new SlotId(slotId)), cancellationToken).ConfigureAwait(false);
        if (occurrenceId is null)
            return new RosterDto(RosterStateKind.NotOpen, null, []);

        var occurrence = await _getOccurrence.HandleAsync(new GetActOccurrenceQuery(tenant, new ActOccurrenceId(occurrenceId.Value)), cancellationToken).ConfigureAwait(false);
        if (occurrence is null)
            return new RosterDto(RosterStateKind.NotOpen, null, []);

        var students = await ResolveConfirmedLinkedStudentsAsync(tenant, slotId, cancellationToken).ConfigureAwait(false);
        var unlinkedStudentCount = (await _bookingClient.GetSlotBookingsAsync(tenant, slotId, cancellationToken).ConfigureAwait(false))
            .Count(b => b.Status == "Confirmed" && students.All(s => s.ClientId != b.ClientId));

        var rows = new List<RosterRowDto>
        {
            new(ActRole.Host, null, "Ви (організатор)", PartFulfilment.Present),
        };

        // The teacher is a row only when the occurrence actually carries a teacher part, and the row's
        // subject is the one the aggregate holds — not one re-derived here from the slot. Open() lays that
        // part for a hired teacher DISTINCT from the host; a host teaching their own class holds the Host
        // part alone, and offering «Присутній» there would call RecordTeacherPresent with the host's own
        // subject, which the aggregate refuses (act.subject_already_holds_role). Ask the occurrence.
        var teacherPart = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Teacher);
        string? unlinkedTeacherName = null;
        if (teacherPart is not null)
        {
            rows.Add(new RosterRowDto(
                ActRole.Teacher,
                teacherPart.Subject,
                detail.InstructorDisplayName,
                teacherPart.Fulfilment));
        }
        else if (detail.InstructorActorId is null && !string.IsNullOrEmpty(detail.InstructorDisplayName))
        {
            // A named teacher who has not linked a platform identity (DEC-032) cannot be a trust subject.
            // Name them, don't drop them: silence would read as «this class has no teacher».
            unlinkedTeacherName = detail.InstructorDisplayName;
        }

        foreach (var student in students)
        {
            var part = occurrence.Parts.FirstOrDefault(p => p.Role == ActRole.Student && p.Subject == student.ActorId);
            rows.Add(new RosterRowDto(ActRole.Student, student.ActorId, student.DisplayName, part?.Fulfilment ?? PartFulfilment.Pending));
        }

        var state = occurrence.Status == OccurrenceStatus.Sealed ? RosterStateKind.Sealed : RosterStateKind.Open;
        return new RosterDto(state, occurrence.OccurrenceId, rows, unlinkedStudentCount, unlinkedTeacherName);
    }

    public async Task<RosterActionResult> RecordStudentPresentAsync(
        Guid tenantId, Guid occurrenceId, Guid studentActorId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        try
        {
            await _recordStudentPresent.HandleAsync(
                new RecordStudentPresentCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(studentActorId)),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId)),
                    CommitKind.Booked),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "act.subject_already_holds_role")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RecordTeacherPresentAsync(
        Guid tenantId, Guid occurrenceId, Guid teacherActorId, Guid recordedByActorId, CancellationToken cancellationToken)
    {
        try
        {
            await _recordTeacherPresent.HandleAsync(
                new RecordTeacherPresentCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    TrustSubjectRef.From(new PlatformActorId(teacherActorId)),
                    TrustSubjectRef.From(new PlatformActorId(recordedByActorId))),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "act.subject_already_holds_role" or "act.role_already_taken")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    public async Task<RosterActionResult> RecordPartNotFulfilledAsync(
        Guid tenantId, Guid occurrenceId, ActRole role, Guid? subjectActorId, DateTimeOffset scheduledStartUtc, CancellationToken cancellationToken)
    {
        try
        {
            await _recordNotFulfilled.HandleAsync(
                new RecordPartNotFulfilledCommand(
                    new TenantId(tenantId),
                    new ActOccurrenceId(occurrenceId),
                    role,
                    scheduledStartUtc,
                    subjectActorId is { } actorId ? TrustSubjectRef.From(new PlatformActorId(actorId)) : null),
                cancellationToken).ConfigureAwait(false);
            return RosterActionResult.Success();
        }
        catch (InvalidOperationException ex) when (ex.Message is "act.occurrence_not_found" or "attendance.window_not_expired")
        {
            return RosterActionResult.Failed(ex.Message);
        }
        // #2708 — every rejection this method never named. Act throws 17 codes, and each invariant added
        // later is an 18th: without a terminal arm they escape and take the circuit down.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return RosterActionResult.Failed(ex.Message);
        }
    }

    // Confirmed bookings whose client already has a platform identity (register-and-claim) — the only
    // students a Pending part / TrustSubjectRef can currently represent. #2278.
    private async Task<IReadOnlyList<(Guid ClientId, Guid ActorId, string DisplayName)>> ResolveConfirmedLinkedStudentsAsync(
        TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var bookings = await _bookingClient.GetSlotBookingsAsync(tenantId, slotId, cancellationToken).ConfigureAwait(false);
        var result = new List<(Guid, Guid, string)>();

        foreach (var booking in bookings.Where(b => b.Status == "Confirmed"))
        {
            var client = await _crmClient.GetClientAsync(tenantId, booking.ClientId, cancellationToken).ConfigureAwait(false);
            if (client?.LinkedActorId is { } actorId)
                result.Add((client.Id, actorId, $"{client.FirstName} {client.LastName}"));
        }

        return result;
    }
}

public sealed record OpenOccurrenceResult(OpenOccurrenceResultKind Kind, Guid? OccurrenceId = null, string? ErrorCode = null)
{
    public static OpenOccurrenceResult Opened(Guid occurrenceId) => new(OpenOccurrenceResultKind.Opened, occurrenceId);
    public static OpenOccurrenceResult AlreadyOpen() => new(OpenOccurrenceResultKind.AlreadyOpen);
    public static OpenOccurrenceResult SlotNotFound() => new(OpenOccurrenceResultKind.SlotNotFound);

    // #2708 — the domain said no for a reason this result has no word for. Act throws 17 codes; this
    // client names 4. Without this the other 13 escaped and killed the circuit.
    public static OpenOccurrenceResult Refused(string code) => new(OpenOccurrenceResultKind.Refused, ErrorCode: code);
}

public enum OpenOccurrenceResultKind
{
    Opened,
    AlreadyOpen,
    SlotNotFound,
    Refused
}

public sealed record SealOccurrenceResult(SealOccurrenceResultKind Kind, string? ErrorCode = null)
{
    public static SealOccurrenceResult Sealed() => new(SealOccurrenceResultKind.Sealed);
    public static SealOccurrenceResult AlreadySealed() => new(SealOccurrenceResultKind.AlreadySealed);
    public static SealOccurrenceResult NotOpen() => new(SealOccurrenceResultKind.NotOpen);
    public static SealOccurrenceResult HasPendingParts() => new(SealOccurrenceResultKind.HasPendingParts);

    public static SealOccurrenceResult Refused(string code) => new(SealOccurrenceResultKind.Refused, ErrorCode: code);
}

public enum SealOccurrenceResultKind
{
    Sealed,
    AlreadySealed,
    NotOpen,
    HasPendingParts,
    Refused
}

public sealed record AttendanceAdminResult(
    AttendanceAdminResultKind Kind,
    AttendanceDto? Record = null,
    string? ErrorCode = null)
{
    public static AttendanceAdminResult Success(AttendanceDto record) =>
        new(AttendanceAdminResultKind.Success, record);

    public static AttendanceAdminResult NotFound() =>
        new(AttendanceAdminResultKind.NotFound);

    public static AttendanceAdminResult AlreadyMarked() =>
        new(AttendanceAdminResultKind.AlreadyMarked);

    public static AttendanceAdminResult Refused(string code) =>
        new(AttendanceAdminResultKind.Refused, ErrorCode: code);
}

public enum AttendanceAdminResultKind
{
    Success,
    NotFound,
    AlreadyMarked,
    Refused
}

// #2278 — the ClassConductSheet roster. UnlinkedCount surfaces confirmed bookings whose client has
// no platform identity — listed as a plain count (not actionable rows) since DEC-057's surrogate
// TrustSubjectRef isn't implemented yet.
// UnlinkedTeacherName (#2719): the class HAS a named teacher, but that person has not linked a platform
// identity (DEC-032), so they cannot be a trust subject and cannot be marked. Before this they were shown
// as a normal, markable row keyed by the studio-instructor row id — a fabricated subject. Naming them in a
// note is the honest form: dropping the row silently would tell the host their class has no teacher.
public sealed record RosterDto(
    RosterStateKind State,
    Guid? OccurrenceId,
    IReadOnlyList<RosterRowDto> Rows,
    int UnlinkedCount = 0,
    string? UnlinkedTeacherName = null);

public enum RosterStateKind { NotOpen, Open, Sealed }

public sealed record RosterRowDto(ActRole Role, Guid? ActorId, string DisplayName, PartFulfilment Fulfilment);

public sealed record RosterActionResult(bool IsSuccess, string? ErrorCode = null)
{
    public static RosterActionResult Success() => new(true);
    public static RosterActionResult Failed(string errorCode) => new(false, errorCode);
}
