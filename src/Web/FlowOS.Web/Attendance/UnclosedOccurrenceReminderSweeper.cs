// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging;
using AttendanceActRole = FlowOS.Modules.Attendance.Domain.ValueObjects.ActRole;

namespace FlowOS.Web.Attendance;

// #5624 — the second of three reminders in epic #5591: an occurrence past its expected end that nobody
// has closed yet. Owner ruling (2026-09-14): the teacher who ran it is reminded 2h after the class ends;
// if still unclosed 12h after the class ends, both the teacher and the host are reminded once more —
// then silence, and OccurrenceTimeoutService takes over. Composed in Web because it spans Attendance
// (occurrence state), Scheduling (the slot's assigned instructor) and Notifications (dispatch), and no
// module may reference another (#1904) — same shape as ClassLifecycleSweeper.
//
// BOUNDED AND IDEMPOTENT WITHOUT A SECOND SOURCE OF TRUTH (AC): "due" is derived every tick straight from
// ActOccurrence's own Status/ExpectedEndAt via the SAME repository method OccurrenceTimeoutService already
// uses (FindOpenPastGraceAsync — Status in {Open, Closing} and ExpectedEndAt <= cutoff), just at a shorter
// cutoff. Once an occurrence is closed (Sealed) or abandoned it drops out of the query on its own — no
// reminder state is stored on the occurrence. Repeat sends within a stage are refused by Notifications'
// own correlation-key dedup (RequestNotificationCommand's unique index on tenant/recipient/correlation/
// channel/template), never by a flag this sweep would have to own and could drift from the occurrence.
public sealed class UnclosedOccurrenceReminderSweeper
{
    public const string TeacherReminderTemplateKey = "attendance.occurrence_needs_closing";
    public const string EscalationTemplateKey = "attendance.occurrence_needs_closing_escalation";

    internal static readonly TimeSpan TeacherReminderDelay = TimeSpan.FromHours(2);
    // #14053 (owner, 2027-01-01) — the Host is told half-way through the grace day, so there is time left to close the class before it closes by itself.
    internal static readonly TimeSpan EscalationDelay = TimeSpan.FromHours(12);

    private readonly IActOccurrenceRepository _occurrences;
    private readonly BookingHostRecipientResolver _teacherResolver;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IStudioLessSenderNameResolver _senderNames;
    private readonly ILogger<UnclosedOccurrenceReminderSweeper> _logger;

    public UnclosedOccurrenceReminderSweeper(
        IActOccurrenceRepository occurrences,
        BookingHostRecipientResolver teacherResolver,
        RequestNotificationHandler requestNotification,
        IStudioLessSenderNameResolver senderNames,
        ILogger<UnclosedOccurrenceReminderSweeper> logger)
    {
        _occurrences = occurrences;
        _teacherResolver = teacherResolver;
        _requestNotification = requestNotification;
        _senderNames = senderNames;
        _logger = logger;
    }

    // Returns the number of reminder notifications actually requested this sweep (for logging only —
    // callers must not infer occurrence counts from it, since one occurrence can produce 0, 1 or 2).
    public async Task<int> SweepAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var sent = 0;

        // Escalation first: at the 12h mark an occurrence is due for BOTH stages, and running escalation
        // first costs nothing (each stage re-reads the occurrence) while keeping the two independent —
        // neither result depends on the other's order.
        sent += await SweepStageAsync(
            now - EscalationDelay, EscalationTemplateKey, includeHost: true, cancellationToken).ConfigureAwait(false);
        sent += await SweepStageAsync(
            now - TeacherReminderDelay, TeacherReminderTemplateKey, includeHost: false, cancellationToken).ConfigureAwait(false);

        return sent;
    }

    private async Task<int> SweepStageAsync(
        DateTimeOffset cutoff, string templateKey, bool includeHost, CancellationToken cancellationToken)
    {
        var due = await _occurrences.FindOpenPastGraceAsync(cutoff, cancellationToken).ConfigureAwait(false);
        var sent = 0;

        foreach (var occurrenceRef in due)
        {
            try
            {
                sent += await RemindOneAsync(occurrenceRef, templateKey, includeHost, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One occurrence's failure must not abort the sweep for the rest — same reasoning as
                // OccurrenceTimeoutService's own per-occurrence catch.
                _logger.LogWarning(
                    ex, "Failed to send {TemplateKey} reminder for ActOccurrence {OccurrenceId}",
                    templateKey, occurrenceRef.OccurrenceId);
            }
        }

        return sent;
    }

    private async Task<int> RemindOneAsync(
        OpenOccurrenceRef occurrenceRef, string templateKey, bool includeHost, CancellationToken cancellationToken)
    {
        // DEC-366 — a class with no studio has no studio roster to resolve a teacher through: its host part IS the teacher.
        if (occurrenceRef.TenantId is not { } tenantGuid)
            return await RemindStudioLessAsync(occurrenceRef, templateKey, cancellationToken).ConfigureAwait(false);

        var tenantId = new TenantId(tenantGuid);
        var occurrence = await _occurrences
            .FindAsync(new ActOccurrenceId(occurrenceRef.OccurrenceId), tenantId, cancellationToken)
            .ConfigureAwait(false);
        // A race with the seal/timeout path between the summary read above and here — nothing left to remind.
        if (occurrence is null)
            return 0;

        var hostSubject = occurrence.Parts.FirstOrDefault(p => p.Role == AttendanceActRole.Host)?.Subject;

        var recipientActorIds = new List<Guid>();

        var teacher = await _teacherResolver
            .ResolveAsync(tenantId, new ScheduleSlotId(occurrence.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);
        if (teacher is { } resolvedTeacher)
            recipientActorIds.Add(resolvedTeacher.ActorId.Value);

        // The hall's Host is not asked to close a class a practitioner holds in the hall (D50-E6, #14063).
        if (includeHost && teacher is not { PractitionersClass: true } && hostSubject is { } host)
            recipientActorIds.Add(host.Opaque);

        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = "/calendar" };

        var sent = 0;
        foreach (var actorId in recipientActorIds.Distinct())
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        NotificationChannel.Email,
                        templateKey,
                        RecipientRef.ForActor(actorId).ToString(),
                        occurrenceRef.OccurrenceId.ToString(),
                        parameters),
                    cancellationToken).ConfigureAwait(false);
                sent++;
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // Already reminded for this occurrence at this stage — the correct outcome of an hourly
                // re-sweep while the occurrence stays overdue, not an error.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    ex, "{TemplateKey} reminder refused for actor {ActorId} on occurrence {OccurrenceId}.",
                    templateKey, actorId, occurrenceRef.OccurrenceId);
            }
        }

        return sent;
    }

    // DEC-366 — the reminder of a class with no studio. The teacher is the HOST part of the occurrence (the sweeper that opened it anchored the class on
    // the slot's practitioner owner); there is no host beside them, so the +12 h escalation goes to the same person, once. Sent in the teacher's name
    // (D42-W3), with no studio. Already sealed or abandoned occurrences are not in FindOpenPastGrace, which is how «the mark is already set» silences it.
    private async Task<int> RemindStudioLessAsync(OpenOccurrenceRef occurrenceRef, string templateKey, CancellationToken cancellationToken)
    {
        var occurrence = await _occurrences
            .FindAsync(new ActOccurrenceId(occurrenceRef.OccurrenceId), tenantId: null, cancellationToken)
            .ConfigureAwait(false);
        if (occurrence is null)
            return 0;

        if (occurrence.Parts.FirstOrDefault(p => p.Role == AttendanceActRole.Host)?.Subject is not { } teacher)
            return 0;

        var teacherActor = new PlatformActorId(teacher.Opaque);
        var parameters = StudioLessSender.Parameters(
            await _senderNames.ResolveAsync(teacherActor, cancellationToken).ConfigureAwait(false),
            new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = "/calendar" });

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    null,
                    NotificationChannel.Email,
                    templateKey,
                    RecipientRef.ForActor(teacher.Opaque).ToString(),
                    occurrenceRef.OccurrenceId.ToString(),
                    parameters),
                cancellationToken).ConfigureAwait(false);
            return 1;
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            return 0;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                ex, "{TemplateKey} reminder refused for actor {ActorId} on studio-less occurrence {OccurrenceId}.",
                templateKey, teacher.Opaque, occurrenceRef.OccurrenceId);
            return 0;
        }
    }
}
