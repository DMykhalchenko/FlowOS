using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Queries;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// Polls NotificationRequest rows in Requested/retry-eligible-Failed state for the Telegram channel
// and delivers them via INotificationSender. This is the only place Notifications and Telegram are
// composed together — a Web-layer composition, matching the pattern PractitionerScheduleClient uses
// for Scheduling+Practitioner (#1904) — module Application projects never reference each other directly.
internal sealed class TelegramNotificationDispatchWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private const int MaxRetryCount = 3;
    private const int BatchSize = 25;
    private const string RecipientTypeClient = "client";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramNotificationDispatchWorker> _logger;

    public TelegramNotificationDispatchWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramNotificationDispatchWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error during Telegram notification dispatch cycle");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();

        var due = await notifications.GetDueForDeliveryAsync(
            NotificationChannel.Telegram, MaxRetryCount, BatchSize, cancellationToken);

        if (due.Count == 0) return;

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        var markSent = scope.ServiceProvider.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = scope.ServiceProvider.GetRequiredService<MarkNotificationFailedHandler>();

        var sentCount = 0;
        var failedCount = 0;

        foreach (var notification in due)
        {
            try
            {
                var outcome = await ProcessOneAsync(notification, bindings, sender, markSent, markFailed, cancellationToken);
                if (outcome) sentCount++; else failedCount++;
            }
            catch (Exception ex)
            {
                // One poisoned item must not starve the rest of the batch — GetDueForDeliveryAsync
                // orders oldest-first, so an unhandled throw here would otherwise block every other
                // due notification behind it on every future cycle.
                _logger.LogError(ex, "Failed to process notification {NotificationId}; continuing with the rest of the batch",
                    notification.Id);
                failedCount++;
            }
        }

        _logger.LogInformation(
            "Telegram notification dispatch cycle: {Processed} processed, {Sent} sent, {Failed} failed",
            due.Count, sentCount, failedCount);
    }

    // Extracted for unit testing — exercises the per-item resolve/send/mark branching without the
    // BackgroundService loop or a real DI scope.
    internal static async Task<bool> ProcessOneAsync(
        NotificationRequest notification,
        ITelegramIdentityBindingRepository bindings,
        INotificationSender sender,
        MarkNotificationSentHandler markSent,
        MarkNotificationFailedHandler markFailed,
        CancellationToken cancellationToken)
    {
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetryOnPermanentFailure = notification.RetryCount + 1 < MaxRetryCount;

        if (!TryParseClientRef(notification.RecipientRef, out var clientId))
        {
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantId, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, DateTimeOffset.UtcNow, willRetryOnPermanentFailure),
                cancellationToken);
            return false;
        }

        var binding = await bindings.FindActiveByClientIdAsync(notification.TenantId, clientId, cancellationToken);
        if (binding?.TelegramChatId is not { } chatId)
        {
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantId, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, DateTimeOffset.UtcNow, willRetryOnPermanentFailure),
                cancellationToken);
            return false;
        }

        var result = await sender.SendAsync(
            notification.TenantId, chatId, notification.TemplateKey, binding.LanguageCode, cancellationToken);

        if (result.Success)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantId, attemptKey,
                result.ProviderMessageId ?? notification.Id.ToString(), DateTimeOffset.UtcNow),
                cancellationToken);
            return true;
        }

        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantId, attemptKey,
            DomainErrorCodes.Notification.DeliveryFailed, DateTimeOffset.UtcNow, willRetryOnPermanentFailure),
            cancellationToken);
        return false;
    }

    private static bool TryParseClientRef(string recipientRef, out Guid clientId)
    {
        clientId = default;
        var parts = recipientRef.Split(':', 2);
        return parts.Length == 2
            && string.Equals(parts[0], RecipientTypeClient, StringComparison.OrdinalIgnoreCase)
            && Guid.TryParse(parts[1], out clientId);
    }
}
