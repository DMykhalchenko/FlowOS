// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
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
internal sealed class DigestDispatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan CycleInterval = TimeSpan.FromMinutes(5);
    private const int BatchSize = 200;


    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DigestDispatchWorker> _logger;

    public DigestDispatchWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<DigestDispatchWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var sender = sp.GetRequiredService<IEmailSender>();
        if (!sender.IsConfigured)
            return;

        var due = await sp.GetRequiredService<IDigestDeliveryQuery>()
            .GetDueAsync(NotificationChannel.Email, EmailDeliveryRetry.MaxAttempts, BatchSize, cancellationToken).ConfigureAwait(false);
        if (due.Count == 0)
            return;

        // Group by recipient — the query is ordered by RecipientRef, so identical refs are adjacent, but
        // grouping is explicit here rather than relying on order.
        foreach (var group in due.GroupBy(n => n.RecipientRef))
        {
            try
            {
                await SendDigestAsync([.. group], sp, sender, _logger, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send digest to {RecipientRef}; continuing with other recipients.", group.Key);
            }
        }
    }

    private static async Task SendDigestAsync(
        IReadOnlyList<NotificationRequest> items, IServiceProvider sp, IEmailSender sender, ILogger logger,
        CancellationToken cancellationToken)
    {
        var markSent = sp.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = sp.GetRequiredService<MarkNotificationFailedHandler>();
        var markUndeliverable = sp.GetRequiredService<MarkNotificationUndeliverableHandler>();

        var address = await ResolveAddressAsync(items[0], sp, cancellationToken).ConfigureAwait(false);

        await SendDigestAsync(
            items, address, sender,
            sp.GetRequiredService<IEmailTemplateResolver>(),
            sp.GetRequiredService<IStringLocalizer<SharedResource>>(),
            sp.GetRequiredService<IEmailLetterComposer>(),
            markSent, markFailed, markUndeliverable, logger, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Compose one message for the group and record the SAME outcome against every row in it. Takes its
    /// dependencies explicitly rather than an <see cref="IServiceProvider"/> — the shape
    /// <c>MessengerNotificationDispatchWorker.ProcessOneAsync</c> already uses — because the thing worth
    /// testing here is the outcome recording, and an IServiceProvider-shaped method can only be tested
    /// through a container. The two defects this method carried (#4133) both lived in branches no test
    /// could reach.
    /// </summary>
    internal static async Task SendDigestAsync(
        IReadOnlyList<NotificationRequest> items,
        string? address,
        IEmailSender sender,
        IEmailTemplateResolver templates,
        IStringLocalizer<SharedResource> localizer,
        IEmailLetterComposer letters,
        MarkNotificationSentHandler markSent,
        MarkNotificationFailedHandler markFailed,
        MarkNotificationUndeliverableHandler markUndeliverable,
        ILogger logger,
        CancellationToken cancellationToken,
        TimeProvider? clock = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();

        if (address is null)
        {
            // #6412 — same rule as the per-item worker: no address is expected, not a failure.
            logger.LogInformation(
                "Digest for {RecipientRef} is undeliverable: recipient_has_no_email ({Count} items)",
                items[0].RecipientRef, items.Count);
            await MarkAllUndeliverableAsync(items, "recipient_has_no_email", markUndeliverable, now, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var (subject, composedBody, html) = Render(items, templates, localizer, letters);

        bool ok;
        try
        {
            ok = await sender.SendAsync(new EmailMessage(address, subject, composedBody, html), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (DispatchFailure.IsPermanentRefusal(ex))
        {
            // #4133 — the sender throws a dot-namespaced key only for PERMANENT failures (a malformed address, a mailbox the
            // server refuses). Retrying those is a loop that never ends — and here it was a loop with nothing to end it at all: the throw escaped before
            // either mark ran, so every row stayed Requested, the due-query re-selected them on the very
            // next tick, and RetryCount (which only MarkFailed increments) never moved. One failed send
            // and one LogError per tick, forever. The per-item worker has caught this since it was
            // written; this path was that same code minus the catch.
            //
            // ex.Message is recorded rather than a single collapsed code, so the two causes stay
            // distinguishable in the row exactly as they are on the per-item path.
            logger.LogInformation(
                "Digest for {RecipientRef} failed: {FailureCode} ({Count} items)",
                items[0].RecipientRef, ex.Message, items.Count);
            await MarkAllFailedAsync(items, ex.Message, willRetry: _ => false, markFailed, now, cancellationToken).ConfigureAwait(false);
            return;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // AUD-NOTI-019 — the same hole #4133 closed for one exception type: anything else the sender throws (an unreachable
            // host surfacing as something other than SmtpException) escaped before either mark ran. Recorded per row with the
            // channel's own ceiling, so RetryCount reaches it instead of the tick-level catch retrying forever.
            logger.LogWarning(ex,
                "Digest for {RecipientRef} failed: {FailureCode} ({Count} items)",
                items[0].RecipientRef, DispatchFailure.CodeOf(ex), items.Count);
            await MarkAllFailedAsync(
                items, DispatchFailure.CodeOf(ex), EmailDeliveryRetry.WillRetryAfterFailure, markFailed, now, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        foreach (var n in items)
        {
            if (ok)
            {
                await markSent.HandleAsync(new MarkNotificationSentCommand(
                    n.Id, n.TenantIdOrNull, $"{n.Id}:digest", ProviderMessageId: $"digest:{n.TenantIdOrNull}", now),
                    cancellationToken).ConfigureAwait(false);
                continue;
            }

            // Per row, not a flat true: at the ceiling the flag has to say so, or the notification centre's
            // "no further attempt" (#3672) is a lie and the due-query's own cap is the only thing stopping
            // a row nobody told the reader about.
            var willRetry = EmailDeliveryRetry.WillRetryAfterFailure(n);
            logger.LogInformation(
                "Digest notification {NotificationId} failed: smtp_transient (willRetry={WillRetry})", n.Id, willRetry);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                n.Id, n.TenantIdOrNull, FailureAttemptKey(n), "smtp_transient", now,
                WillRetry: willRetry),
                cancellationToken).ConfigureAwait(false);
        }
    }

    // #4681 — the digest's every string, chosen here and nowhere else, under the ONE culture scope its
    // per-item twin (EmailNotificationDispatchWorker.Render) uses. A worker runs outside a request, so
    // nothing has resolved a culture for it and the localizer would otherwise answer in whatever language
    // the host process defaults to — English, on a container that ships no LANG.
    internal static (string Subject, string Body, string? Html) Render(
        IReadOnlyList<NotificationRequest> items,
        IEmailTemplateResolver templates,
        IStringLocalizer<SharedResource> localizer,
        IEmailLetterComposer letters)
    {
        using var culture = NotificationCulture.Render();

        // Resolved ONCE and handed to both halves. Resolving a second time for the HTML would re-run the
        // resolver over every item on every digest tick — and for the five keys with RequiredParameters
        // that means a duplicate "requires parameters … missing" warning per item, per tick, forever.
        var resolved = items
            .Select(n =>
            {
                var (itemSubject, itemBody) = templates.Resolve(n.TemplateKey);
                return new EmailLetterDigestItem(n.TemplateKey, itemSubject, itemBody);
            })
            .ToArray();

        var (subject, composedBody) = ComposeDigest(resolved, localizer);

        // #4124 — the digest's HTML half. A digest is a CONTAINER, not a seventh mood: one letter, one
        // wordmark, the digest's own headline, then N entries reduced to eyebrow + subject + body. No
        // per-entry CTA — N buttons in one letter is N primary actions, which §3 forbids.
        var html = letters.ComposeDigest(
            subject, localizer["Notifications.Digest.Header", items.Count].Value, resolved);

        return (subject, composedBody, html);
    }

    // AUD-NOTI-019 — MarkFailed is idempotent per attempt key, so a key shared by every attempt (`{id}:digest`) made the second
    // failure a no-op: RetryCount stuck at 1 and a digest row could never reach the ceiling. Sent and Undeliverable are terminal,
    // so they keep the single key.
    private static string FailureAttemptKey(NotificationRequest n) => $"{n.Id}:digest:{n.RetryCount + 1}";

    private static async Task MarkAllFailedAsync(
        IReadOnlyList<NotificationRequest> items, string code, Func<NotificationRequest, bool> willRetry,
        MarkNotificationFailedHandler markFailed, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var n in items)
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                n.Id, n.TenantIdOrNull, FailureAttemptKey(n), code, now, willRetry(n)),
                cancellationToken).ConfigureAwait(false);
    }

    private static async Task MarkAllUndeliverableAsync(
        IReadOnlyList<NotificationRequest> items, string code,
        MarkNotificationUndeliverableHandler markUndeliverable, DateTimeOffset now, CancellationToken cancellationToken)
    {
        foreach (var n in items)
            await markUndeliverable.HandleAsync(new MarkNotificationUndeliverableCommand(
                n.Id, n.TenantIdOrNull, $"{n.Id}:digest", code, now),
                cancellationToken).ConfigureAwait(false);
    }

    // The BATCHING itself, made pure so it is testable: N notifications → ONE subject + one body that
    // itemizes every one of them. This is the behaviour that distinguishes a digest from delayed individual
    // sends, so it is the thing worth a test.
    internal static (string Subject, string Body) ComposeDigest(
        IReadOnlyList<EmailLetterDigestItem> items,
        IStringLocalizer<SharedResource> localizer)
    {
        var lines = items.Select(item => $"• {item.Subject}\n  {item.Body}");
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

        // DEC-366 — a client ref is a studio's row; a request with no studio is addressed by `actor:` only, so this is unreachable for one.
        if (notification.TenantIdOrNull is not { } studio)
            return null;

        var clients = sp.GetRequiredService<IClientRepository>();
        var client = await clients.FindAsync(new ClientId(recipient.Id), studio, cancellationToken).ConfigureAwait(false);
        return client is null || client.IsErased || string.IsNullOrWhiteSpace(client.Email) ? null : client.Email;
    }
}
