// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// #8656 — a present student's visit was not drawn when the class sealed, and nothing retries it: the studio is owed a
// visit it will not otherwise learn about. Before this the only trace was one error log line.
//
// Email only, on purpose: the studio-side alert needs to reach a host who has connected nothing (the same floor as
// HostChannelReachability's "email is never filtered out"). The correlation key is the attendance — one student's visit —
// so an at-least-once redelivery collides with the row the first attempt wrote instead of sending twice.
public sealed class VisitDrawFailedHostAlertHandler : IOutboxEventHandler
{
    public const string TemplateKey = "attendance.host_visit_not_drawn";

    private readonly BookingHostRecipientResolver _recipients;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<VisitDrawFailedHostAlertHandler> _logger;

    public VisitDrawFailedHostAlertHandler(
        BookingHostRecipientResolver recipients,
        RequestNotificationHandler requestNotification,
        ILogger<VisitDrawFailedHostAlertHandler> logger)
    {
        _recipients = recipients;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(VisitDrawFailed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<VisitDrawFailedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.visit_draw_failed_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        var resolved = await _recipients
            .ResolveAsync(tenantId, new ScheduleSlotId(payload.SlotId.Value), cancellationToken)
            .ConfigureAwait(false);
        if (resolved is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for the visit not drawn for attendance {AttendanceId} on tenant {TenantId} — " +
                "studio has no linked instructor and no Host-role account. Not retried.",
                payload.AttendanceId, tenantId.Value);
            return;
        }

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    NotificationChannel.Email,
                    TemplateKey,
                    RecipientRef.ForActor(resolved.Value.ActorId.Value).ToString(),
                    payload.AttendanceId.ToString(),
                    new Dictionary<string, string>(),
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
                TemplateKey, message.Id, ex.Message);
        }
    }

    // Value objects serialise as { "Value": "<guid>" }.
    private sealed record VisitDrawFailedPayload(GuidValue TenantId, GuidValue SlotId, Guid AttendanceId);

    private sealed record GuidValue(Guid Value);
}
