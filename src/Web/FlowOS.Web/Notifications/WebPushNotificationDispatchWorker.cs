// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

// #7454, DEC-264 D22-P1 — the Web-Push channel's dispatcher. Mirrors EmailNotificationDispatchWorker deliberately: same due-batch, same attempt
// key, same mark-sent/mark-failed, same "one poisoned item must not starve the batch". The difference a push makes is the TARGET — a person
// has zero or more devices, each a PushSubscription — and the 404/410 outcome, which DELETES the device's subscription (DoD).
internal sealed class WebPushNotificationDispatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan CycleInterval = TimeSpan.FromSeconds(30);
    private const int BatchSize = 20;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WebPushNotificationDispatchWorker> _logger;

    public WebPushNotificationDispatchWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<WebPushNotificationDispatchWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var sender = sp.GetRequiredService<IWebPushSender>();

        // Not configured is not failed (the IEmailSender.IsConfigured contract): with no VAPID keys we leave the queue pending rather than
        // burning the retry count on a config that has not arrived.
        if (!sender.IsConfigured)
            return;

        var notifications = sp.GetRequiredService<INotificationRepository>();
        var due = await notifications
            .GetDueForDeliveryAsync(NotificationChannel.WebPush, WebPushDeliveryRetry.MaxAttempts, BatchSize, cancellationToken)
            .ConfigureAwait(false);
        if (due.Count == 0) return;

        var sent = 0;
        var failed = 0;
        foreach (var notification in due)
        {
            try
            {
                if (await ProcessOneAsync(notification, sp, sender, _logger, cancellationToken).ConfigureAwait(false))
                    sent++;
                else
                    failed++;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process web-push notification {NotificationId}; continuing with the batch.", notification.Id);
                failed++;
            }
        }

        _logger.LogInformation("Web-push dispatch cycle: {Processed} processed, {Sent} sent, {Failed} failed", due.Count, sent, failed);
    }

    // internal for the tests that drive one notification through resolve → send-to-each-device → mark, without the BackgroundService loop.
    internal static async Task<bool> ProcessOneAsync(
        NotificationRequest notification, IServiceProvider sp, IWebPushSender sender, ILogger logger, CancellationToken cancellationToken,
        TimeProvider? clock = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var markSent = sp.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = sp.GetRequiredService<MarkNotificationFailedHandler>();
        var markUndeliverable = sp.GetRequiredService<MarkNotificationUndeliverableHandler>();
        var subscriptions = sp.GetRequiredService<IPushSubscriptionRepository>();

        // A push reaches a PERSON's devices, so only an `actor:` recipient has any (a `client:` row is a studio's customer, not a platform
        // actor with a subscription). Either way, no device is an EXPECTED outcome, not a failure — Undeliverable, like email's no-address.
        if (!RecipientRef.TryParse(notification.RecipientRef, out var recipient) || !recipient.IsActor)
            return await UndeliverableAsync("recipient_not_a_push_actor").ConfigureAwait(false);

        var actor = new PlatformActorId(recipient.Id);
        var devices = await subscriptions.GetByActorAsync(actor, cancellationToken).ConfigureAwait(false);
        if (devices.Count == 0)
            return await UndeliverableAsync("recipient_has_no_push").ConfigureAwait(false);

        WebPushPayload payload;
        try
        {
            payload = sp.GetRequiredService<IWebPushPayloadResolver>().Resolve(notification);
        }
        catch (InvalidOperationException ex)
        {
            // flowos-ops#3376 — a row that cannot be worded is marked failed and spends an attempt: left to escape, it stayed due and failed again on every tick.
            logger.LogError(ex, "Web-push notification {NotificationId} has no text for {TemplateKey}.", notification.Id, notification.TemplateKey);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey, "push_unworded", now, WebPushDeliveryRetry.WillRetryAfterFailure(notification)), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var anySent = false;
        var anyRetry = false;
        var removed = 0;
        foreach (var device in devices)
        {
            WebPushOutcome outcome;
            try
            {
                outcome = await sender
                    .SendAsync(new WebPushTarget(device.Endpoint, device.P256dh, device.Auth), payload, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                // AUD-NOTI-019 — a sender that throws is a retry for THIS device, not for the batch: left to escape, the row would stay
                // Requested, and only MarkFailed advances RetryCount, so it would be re-selected every cycle with no ceiling.
                logger.LogWarning(ex, "Web-push send to a device of notification {NotificationId} threw; treating it as a retry.", notification.Id);
                outcome = WebPushOutcome.Retry;
            }
            switch (outcome)
            {
                case WebPushOutcome.Sent:
                    anySent = true;
                    break;
                case WebPushOutcome.Gone:
                    // 404 / 410 — the endpoint is gone for good (DoD). Remove the device so nothing tries it again.
                    await subscriptions.RemoveAsync(device, cancellationToken).ConfigureAwait(false);
                    removed++;
                    break;
                default:
                    anyRetry = true;
                    break;
            }
        }

        if (removed > 0)
            await subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (anySent)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey, ProviderMessageId: attemptKey, now), cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        if (anyRetry)
        {
            var willRetry = WebPushDeliveryRetry.WillRetryAfterFailure(notification);
            logger.LogInformation("Web-push notification {NotificationId} failed: push_transient (willRetry={WillRetry})", notification.Id, willRetry);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey, "push_transient", now, willRetry), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        // Every device answered 404/410 and was removed: there is nothing left to deliver to, so this is undeliverable now, not a retry.
        return await UndeliverableAsync("push_all_subscriptions_gone").ConfigureAwait(false);

        async Task<bool> UndeliverableAsync(string reason)
        {
            logger.LogInformation("Web-push notification {NotificationId} is undeliverable: {Reason}", notification.Id, reason);
            await markUndeliverable.HandleAsync(new MarkNotificationUndeliverableCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey, reason, now), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }
    }
}
