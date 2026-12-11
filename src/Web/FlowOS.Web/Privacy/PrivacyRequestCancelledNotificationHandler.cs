// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// DEC-326 / DEC-339 item 3 (#7628) — the person withdrew their own account-deletion request, and is told it is withdrawn.
/// The mirror of <see cref="PrivacyRequestResolvedNotificationHandler"/>, which tells them a request was resolved by an operator: a
/// withdrawal has no operator and no obligation type, so it does not share that base. The account survives, so no address is captured here.
/// </summary>
public sealed class PrivacyRequestCancelledNotificationHandler : IOutboxEventHandler
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<PrivacyRequestCancelledNotificationHandler> _logger;

    public PrivacyRequestCancelledNotificationHandler(
        RequestNotificationHandler requestNotification,
        ILogger<PrivacyRequestCancelledNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequestCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CancelledPayload>(message.Payload);
        if (payload?.ActorId is null || payload.RequestId is null)
            throw new InvalidOperationException("outbox.privacy_request_cancelled_unreadable");

        var recipient = RecipientRef.ForActor(payload.ActorId.Value).ToString();
        var parameters = ImmutableDictionary<string, string>.Empty
            .Add(NotificationParameterKeys.TargetRoute, PrivacyRequestResolvedNotificationHandler.PrivacyPage);

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform, channel, PrivacyNotificationTemplateKeys.DeletionCancelled, recipient,
                        payload.RequestId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for outbox message {OutboxId}: {Code}.",
                    PrivacyNotificationTemplateKeys.DeletionCancelled, channel, message.Id, ex.Message);
            }
        }
    }

    private sealed record CancelledPayload(GuidValue? ActorId, GuidValue? RequestId);

    private sealed record GuidValue(Guid Value);
}
