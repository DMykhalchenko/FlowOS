using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Notifications;

// #2862 — THE BATCHING HALF OF DIGEST. The per-item Email/Telegram workers skip digest-flagged rows
// (GetDueForDeliveryAsync excludes `IsDigest`); this worker owns them. Each cycle it takes the digest rows
// whose batch boundary has passed, groups them by recipient, and sends ONE combined email per person instead
// of one message each — then marks every row in the group sent.
//
// Email only, deliberately (this slice): Email's sender takes an arbitrary body, so a combined message is
// natural. Telegram's sender accepts only a templateKey (no body path), so a Telegram digest needs a new
// sender method — a documented follow-up. Until then a digest-eligible Telegram notification simply is never
// flagged for digest (the handler only flags actor-addressed ones, and staff reach on Email), so nothing is
// stranded.
internal sealed class DigestDispatchWorker : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
    private const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DigestDispatchWorker> _logger;

    public DigestDispatchWorker(IServiceScopeFactory scopeFactory, ILogger<DigestDispatchWorker> logger)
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
                _logger.LogError(ex, "Digest dispatch cycle failed; retrying on the next tick.");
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
        if (!sender.IsConfigured)
            return;

        var due = await sp.GetRequiredService<IDigestDeliveryQuery>()
            .GetDueAsync(NotificationChannel.Email, BatchSize, cancellationToken).ConfigureAwait(false);
        if (due.Count == 0)
            return;

        // Group by recipient — the query is ordered by RecipientRef, so identical refs are adjacent, but
        // grouping is explicit here rather than relying on order.
        foreach (var group in due.GroupBy(n => n.RecipientRef))
        {
            try
            {
                await SendDigestAsync([.. group], sp, sender, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send digest to {RecipientRef}; continuing with other recipients.", group.Key);
            }
        }
    }

    private static async Task SendDigestAsync(
        IReadOnlyList<NotificationRequest> items, IServiceProvider sp, IEmailSender sender, CancellationToken cancellationToken)
    {
        var tenantId = items[0].TenantId;
        var markSent = sp.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = sp.GetRequiredService<MarkNotificationFailedHandler>();

        var address = await ResolveAddressAsync(items[0], sp, cancellationToken).ConfigureAwait(false);
        if (address is null)
        {
            foreach (var n in items)
                await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                    n.Id, n.TenantId, $"{n.Id}:digest", "recipient_has_no_email", DateTimeOffset.UtcNow, WillRetry: false),
                    cancellationToken).ConfigureAwait(false);
            return;
        }

        var localizer = sp.GetRequiredService<IStringLocalizer<SharedResource>>();
        var templates = sp.GetRequiredService<IEmailTemplateResolver>();

        var (subject, composedBody) = ComposeDigest(items, templates, localizer);
        var ok = await sender.SendAsync(new EmailMessage(address, subject, composedBody), cancellationToken).ConfigureAwait(false);

        foreach (var n in items)
        {
            if (ok)
                await markSent.HandleAsync(new MarkNotificationSentCommand(
                    n.Id, n.TenantId, $"{n.Id}:digest", ProviderMessageId: $"digest:{tenantId}", DateTimeOffset.UtcNow),
                    cancellationToken).ConfigureAwait(false);
            else
                await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                    n.Id, n.TenantId, $"{n.Id}:digest", "smtp_transient", DateTimeOffset.UtcNow, WillRetry: true),
                    cancellationToken).ConfigureAwait(false);
        }
    }

    // The BATCHING itself, made pure so it is testable: N notifications → ONE subject + one body that
    // itemizes every one of them. This is the behaviour that distinguishes a digest from delayed individual
    // sends, so it is the thing worth a test.
    internal static (string Subject, string Body) ComposeDigest(
        IReadOnlyList<NotificationRequest> items,
        IEmailTemplateResolver templates,
        IStringLocalizer<SharedResource> localizer)
    {
        var lines = items.Select(n =>
        {
            var (subject, body) = templates.Resolve(n.TemplateKey);
            return $"• {subject}\n  {body}";
        });
        var subject = localizer["Notifications.Digest.Subject"].Value;
        var header = localizer["Notifications.Digest.Header", items.Count].Value;
        return (subject, $"{header}\n\n{string.Join("\n\n", lines)}");
    }

    private static async Task<string?> ResolveAddressAsync(
        NotificationRequest notification, IServiceProvider sp, CancellationToken cancellationToken)
    {
        if (!RecipientRef.TryParse(notification.RecipientRef, out var recipient))
            return null;

        if (recipient.IsActor)
        {
            var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
            var user = await users.FindByIdAsync(recipient.Id.ToString()).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(user?.Email) ? null : user.Email;
        }

        var clients = sp.GetRequiredService<IClientRepository>();
        var client = await clients.FindAsync(new ClientId(recipient.Id), notification.TenantId, cancellationToken).ConfigureAwait(false);
        return client is null || client.IsErased || string.IsNullOrWhiteSpace(client.Email) ? null : client.Email;
    }
}
