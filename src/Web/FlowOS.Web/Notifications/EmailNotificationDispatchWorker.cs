using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Notifications;

// #1967 — THE EMAIL CHANNEL, WHICH WAS DECLARED AND NEVER BUILT.
//
// `NotificationChannel.Email` has been an enum value since the beginning, and nothing implemented it. Every
// notification ever requested on it was queued, retried, and delivered to nobody — including
// `collaboration.invited`, the only notification the product has ever addressed to a teacher.
//
// This is not "one more channel". Telegram delivery REFUSES any recipient that is not a `client:<guid>`, and
// a teacher is not a client of the studio — so Telegram cannot reach a practitioner at all (#2671). Email
// takes a person's own address. **This is the first channel that can reach a teacher or a host.**
//
// Mirrors TelegramNotificationDispatchWorker deliberately: same due-batch, same attempt key, same
// mark-sent/mark-failed, same "one poisoned item must not starve the batch". Two workers, one shape.
internal sealed class EmailNotificationDispatchWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);
    private const int MaxRetryCount = 5;
    private const int BatchSize = 20;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailNotificationDispatchWorker> _logger;

    public EmailNotificationDispatchWorker(IServiceScopeFactory scopeFactory, ILogger<EmailNotificationDispatchWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email notification dispatch cycle failed; retrying on the next tick.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                return;
        }
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var sender = sp.GetRequiredService<IEmailSender>();

        // NOT CONFIGURED IS NOT THE SAME AS FAILED. With no SMTP host we leave the queue alone: marking them
        // failed would burn the retry count on a config that has not arrived yet, and the real messages would
        // be discarded the moment it does.
        if (!sender.IsConfigured)
            return;

        var notifications = sp.GetRequiredService<INotificationRepository>();

        var due = await notifications
            .GetDueForDeliveryAsync(NotificationChannel.Email, MaxRetryCount, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (due.Count == 0) return;

        var sent = 0;
        var failed = 0;

        foreach (var notification in due)
        {
            try
            {
                if (await ProcessOneAsync(notification, sp, sender, cancellationToken).ConfigureAwait(false))
                    sent++;
                else
                    failed++;
            }
            catch (Exception ex)
            {
                // Oldest-first ordering means an unhandled throw here would park every other due notification
                // behind this one, on every future cycle. Same lesson as the Telegram worker's.
                _logger.LogError(ex, "Failed to process email notification {NotificationId}; continuing with the batch.",
                    notification.Id);
                failed++;
            }
        }

        _logger.LogInformation("Email dispatch cycle: {Processed} processed, {Sent} sent, {Failed} failed",
            due.Count, sent, failed);
    }

    private static async Task<bool> ProcessOneAsync(
        NotificationRequest notification,
        IServiceProvider sp,
        IEmailSender sender,
        CancellationToken cancellationToken)
    {
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetry = notification.RetryCount + 1 < MaxRetryCount;

        var markSent = sp.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = sp.GetRequiredService<MarkNotificationFailedHandler>();

        var address = await ResolveAddressAsync(notification, sp, cancellationToken).ConfigureAwait(false);

        if (address is null)
        {
            // No address is PERMANENT for this recipient: retrying cannot conjure one. Say which, rather than
            // failing silently — «RecipientNotResolved» with no reason is how #2570's Telegram bug hid.
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantId, attemptKey,
                "recipient_has_no_email", DateTimeOffset.UtcNow, WillRetry: false), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var templates = sp.GetRequiredService<IEmailTemplateResolver>();
        var (subject, body) = templates.Resolve(notification.TemplateKey);

        try
        {
            var ok = await sender
                .SendAsync(new EmailMessage(address, subject, body), cancellationToken)
                .ConfigureAwait(false);

            if (ok)
            {
                await markSent.HandleAsync(new MarkNotificationSentCommand(
                    notification.Id, notification.TenantId, attemptKey,
                    ProviderMessageId: attemptKey, DateTimeOffset.UtcNow), cancellationToken)
                    .ConfigureAwait(false);
                return true;
            }

            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantId, attemptKey,
                "smtp_transient", DateTimeOffset.UtcNow, willRetry), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }
        catch (InvalidOperationException ex)
        {
            // The sender throws only for PERMANENT failures (a malformed address, a mailbox the server
            // refuses). Retrying those is a loop that never ends.
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantId, attemptKey,
                ex.Message, DateTimeOffset.UtcNow, WillRetry: false), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }
    }

    // `actor:<guid>` → the PERSON's own account address. `client:<guid>` → the address the studio holds for
    // them. Telegram can only do the second, which is exactly why it cannot reach a teacher (#2671).
    private static async Task<string?> ResolveAddressAsync(
        NotificationRequest notification, IServiceProvider sp, CancellationToken cancellationToken)
    {
        var parts = notification.RecipientRef.Split(':', 2);
        if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id))
            return null;

        switch (parts[0])
        {
            case "actor":
                {
                    var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
                    var user = await users.FindByIdAsync(id.ToString()).ConfigureAwait(false);
                    return string.IsNullOrWhiteSpace(user?.Email) ? null : user.Email;
                }

            case "client":
                {
                    var clients = sp.GetRequiredService<IClientRepository>();
                    var client = await clients
                        .FindAsync(new FlowOS.Modules.CRM.Domain.ValueObjects.ClientId(id), notification.TenantId, cancellationToken)
                        .ConfigureAwait(false);

                    // An erased client has no address to write to, and that is the point of erasing them (#2369).
                    return client is null || client.IsErased || string.IsNullOrWhiteSpace(client.Email)
                        ? null
                        : client.Email;
                }

            default:
                return null;
        }
    }
}
