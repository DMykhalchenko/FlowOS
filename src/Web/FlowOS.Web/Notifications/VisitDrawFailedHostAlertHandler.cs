// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #8656 — a present student's visit was not drawn when the class sealed, and nothing retries it: the studio is owed a
// visit it will not otherwise learn about. Before this the only trace was one error log line.
//
// Email only, on purpose: the studio-side alert needs to reach a host who has connected nothing (the same floor as
// HostChannelReachability's "email is never filtered out"). The correlation key is the attendance — one student's visit —
// so an at-least-once redelivery collides with the row the first attempt wrote instead of sending twice.
//
// #14057 — a teacher's own abonement is told to the teacher, the class owner, with no studio on the request: the hall of a rented
// class has no part in it (D50-E6), and a class with no studio has no tenant to name (DEC-364).
public sealed class VisitDrawFailedHostAlertHandler : IOutboxEventHandler
{
    public const string TemplateKey = "attendance.host_visit_not_drawn";
    public const string TeacherTemplateKey = "attendance.teacher_visit_not_drawn";

    private readonly BookingHostRecipientResolver _recipients;
    private readonly IScheduleSlotRepository _slots;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<VisitDrawFailedHostAlertHandler> _logger;

    public VisitDrawFailedHostAlertHandler(
        BookingHostRecipientResolver recipients,
        IScheduleSlotRepository slots,
        RequestNotificationHandler requestNotification,
        ILogger<VisitDrawFailedHostAlertHandler> logger)
    {
        _recipients = recipients;
        _slots = slots;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(VisitDrawFailed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<VisitDrawFailedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.visit_draw_failed_unreadable");

        var slotId = new ScheduleSlotId(payload.SlotId.Value);

        if (payload.TeachersAbonement)
        {
            var slot = await _slots.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);
            if (slot is not { Owner.Kind: SlotOwnerKind.Practitioner })
            {
                _logger.LogWarning(
                    "No teacher to tell about the visit not drawn for attendance {AttendanceId}: slot {SlotId} is gone or is not a teacher's. Not retried.",
                    payload.AttendanceId, slotId.Value);
                return;
            }

            var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = NotificationTarget.ForEvent(slotId.Value) };
            await RequestAsync(null, TeacherTemplateKey, slot.Owner.Id, parameters, payload.AttendanceId, message, cancellationToken).ConfigureAwait(false);
            return;
        }

        var tenantId = new TenantId((payload.TenantId ?? throw new InvalidOperationException("outbox.visit_draw_failed_unreadable")).Value);

        var resolved = await _recipients
            .ResolveAsync(tenantId, slotId, cancellationToken)
            .ConfigureAwait(false);
        if (resolved is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for the visit not drawn for attendance {AttendanceId} on tenant {TenantId} — " +
                "studio has no linked instructor and no Host-role account. Not retried.",
                payload.AttendanceId, tenantId.Value);
            return;
        }

        await RequestAsync(tenantId, TemplateKey, resolved.Value.ActorId.Value, [], payload.AttendanceId, message, cancellationToken).ConfigureAwait(false);
    }

    private async Task RequestAsync(
        TenantId? tenantId, string templateKey, Guid actorId, Dictionary<string, string> parameters, Guid attendanceId, OutboxMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    NotificationChannel.Email,
                    templateKey,
                    RecipientRef.ForActor(actorId).ToString(),
                    attendanceId.ToString(),
                    parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. " +
                "Not retried — a rejection does not become acceptance.",
                templateKey, message.Id, ex.Message);
        }
    }

    // Value objects serialise as { "Value": "<guid>" }.
    private sealed record VisitDrawFailedPayload(GuidValue? TenantId, GuidValue SlotId, Guid AttendanceId, bool TeachersAbonement = false);

    private sealed record GuidValue(Guid Value);
}
