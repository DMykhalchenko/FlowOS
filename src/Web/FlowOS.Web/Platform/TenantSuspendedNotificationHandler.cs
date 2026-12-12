// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

/// <summary>
/// DEC-339 item 3 (#7628) — the platform operator suspended a space, and its owner is told. Web layer, like every outbox
/// consumer here: Platform must not reference Notifications (#1904). The text carries no cause — the operator's free text
/// (<c>TenantSuspended.Reason</c>) stays with the operator and the audit trail (DEC-296 K-T2).
/// </summary>
public sealed class TenantSuspendedNotificationHandler : IOutboxEventHandler
{
    // The same three channels as the Pro subscription's notices to the same person: a suspension has no screen the owner is already looking at.
    private static readonly NotificationChannel[] Channels =
        [NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.InApp];

    private readonly ITenantHostResolver _hostResolver;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<TenantSuspendedNotificationHandler> _logger;

    public TenantSuspendedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<TenantSuspendedNotificationHandler> logger)
    {
        _hostResolver = hostResolver;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(TenantSuspended).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SuspendedPayload>(message.Payload);
        if (payload?.TenantId is null)
            throw new InvalidOperationException("outbox.tenant_suspended_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var host = await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (host is null)
        {
            _logger.LogWarning("Tenant {TenantId} has no host account to tell of its suspension. Not retried.", tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(host.Value.Value).ToString();
        // The moment of the suspension: a later suspension of the same space, after it was lifted, is a new notice and not a replay of this one.
        var correlationKey = $"{tenantId.Value}:{payload.OccurredAtUtc:O}";
        var parameters = new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = "/account/tenant-unavailable" };

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId, channel, TenantNotificationTemplateKeys.Suspended, recipient, correlationKey, parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery: a replay collides with the row the first attempt wrote.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the suspension notice on channel {Channel} for tenant {TenantId}: {Code}. Not retried.",
                    channel, tenantId.Value, ex.Message);
            }
        }
    }

    private sealed record SuspendedPayload(GuidValue? TenantId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
