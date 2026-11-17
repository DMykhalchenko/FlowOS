// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Email;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications.Letter;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Notifications;

// #1967 — THE EMAIL CHANNEL, WHICH WAS DECLARED AND NEVER BUILT.
//
// `NotificationChannel.Email` has been an enum value since the beginning, and nothing implemented it. Every
// notification ever requested on it was queued, retried, and delivered to nobody — including
// `collaboration.invited`, the only notification the product has ever addressed to a teacher.
//
// This was not "one more channel". When it landed it was the FIRST channel that could reach a teacher or a
// host at all: Telegram refused any recipient that was not a `client:<guid>`, and staff are nobody's client.
// Telegram now addresses a person too (#2671), so email is no longer the only door — but it is still the one
// that needs no app and no connecting step, and the only one that works before a person has linked anything.
//
// Mirrors TelegramNotificationDispatchWorker deliberately: same due-batch, same attempt key, same
// mark-sent/mark-failed, same "one poisoned item must not starve the batch". Two workers, one shape.
internal sealed class EmailNotificationDispatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan CycleInterval = TimeSpan.FromSeconds(30);
    private const int BatchSize = 20;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailNotificationDispatchWorker> _logger;

    public EmailNotificationDispatchWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<EmailNotificationDispatchWorker> logger)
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

        // NOT CONFIGURED IS NOT THE SAME AS FAILED. With no SMTP host we leave the queue alone: marking them
        // failed would burn the retry count on a config that has not arrived yet, and the real messages would
        // be discarded the moment it does.
        if (!sender.IsConfigured)
            return;

        var notifications = sp.GetRequiredService<INotificationRepository>();

        var due = await notifications
            .GetDueForDeliveryAsync(NotificationChannel.Email, EmailDeliveryRetry.MaxAttempts, BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (due.Count == 0) return;

        var sent = 0;
        var failed = 0;

        foreach (var notification in due)
        {
            try
            {
                // D22-R4 — a fallback of a push that was delivered is not sent.
                if (await FallbackGate.HandledAsync(notification, sp, null, cancellationToken).ConfigureAwait(false)) continue;

                if (await ProcessOneAsync(notification, sp, sender, _logger, cancellationToken).ConfigureAwait(false))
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

    // internal for the tests that drive one notification through resolve → render → send → mark without the BackgroundService loop.
    internal static async Task<bool> ProcessOneAsync(
        NotificationRequest notification,
        IServiceProvider sp,
        IEmailSender sender,
        ILogger logger,
        CancellationToken cancellationToken,
        TimeProvider? clock = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetry = EmailDeliveryRetry.WillRetryAfterFailure(notification);

        var markSent = sp.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = sp.GetRequiredService<MarkNotificationFailedHandler>();
        var markUndeliverable = sp.GetRequiredService<MarkNotificationUndeliverableHandler>();

        var address = await ResolveAddressAsync(notification, sp, cancellationToken).ConfigureAwait(false);

        if (address is null)
        {
            // #6412 — no address is an EXPECTED outcome for a phone-only client, not a delivery
            // failure: nothing will ever retry it and nothing could. Undeliverable, not MarkFailed, so
            // *Failed alerting stops firing on every phone-only booking.
            //
            // Logged here (flowos-ops#2097, section Also) so Loki answers "why" without a DB read.
            logger.LogInformation(
                "Email notification {NotificationId} is undeliverable: recipient_has_no_email", notification.Id);
            await markUndeliverable.HandleAsync(new MarkNotificationUndeliverableCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                "recipient_has_no_email", now), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        var (subject, body, html) = Render(
            notification,
            sp.GetRequiredService<IEmailTemplateResolver>(),
            sp.GetRequiredService<IEmailLetterComposer>());

        var message = BuildMessage(
            notification.TemplateKey, address, subject, body, html,
            sp.GetRequiredService<IOptions<EmailOptions>>().Value,
            // D42-K-E2 — «{teacher} через FlowOS» for a class with no space, «{space} через FlowOS» for a letter of a space's own matter, the platform's own
            // name for everything else; the address is the platform's no-reply in all three.
            StudioLessSender.FromNameOf(notification.Parameters)
                ?? await SpaceSender.FromNameAsync(notification, sp.GetService<ITenantRepository>(), cancellationToken).ConfigureAwait(false));

        bool ok;
        try
        {
            ok = await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (DispatchFailure.IsPermanentRefusal(ex))
        {
            // The sender throws a domain key only for PERMANENT failures (a malformed address, a mailbox the
            // server refuses). Retrying those is a loop that never ends.
            logger.LogInformation(
                "Email notification {NotificationId} failed: {FailureCode}", notification.Id, ex.Message);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                ex.Message, now, WillRetry: false), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // AUD-NOTI-019 — anything the sender does not map. Only MarkFailed advances RetryCount, so letting
            // this reach the tick-level catch would re-select the row every 30 s with no ceiling.
            logger.LogWarning(ex,
                "Email notification {NotificationId} failed: {FailureCode} (willRetry={WillRetry})",
                notification.Id, DispatchFailure.CodeOf(ex), willRetry);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                DispatchFailure.CodeOf(ex), now, willRetry), cancellationToken)
                .ConfigureAwait(false);
            return false;
        }

        if (ok)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                ProviderMessageId: attemptKey, now), cancellationToken)
                .ConfigureAwait(false);
            return true;
        }

        logger.LogInformation(
            "Email notification {NotificationId} failed: smtp_transient (willRetry={WillRetry})",
            notification.Id, willRetry);
        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantIdOrNull, attemptKey,
            "smtp_transient", now, willRetry), cancellationToken)
            .ConfigureAwait(false);
        return false;
    }

    // #4681 — EVERY string in the letter is chosen here, and this is the only place that decides which
    // language that is. The resolver and the composer both read `CultureInfo.CurrentUICulture`, and a
    // worker has no request to have set one — so without this scope the letter's language was the host
    // process's, i.e. English on any container that ships no LANG. `EmailLetterComposer.Language` already
    // documented that consequence and acted on it only for the `lang` attribute; the copy itself went out
    // untranslated.
    //
    // Subject, body and HTML are rendered together, inside ONE scope, for the reason BuildMessage below
    // exists: three call sites that must agree on a language will eventually disagree, and a letter whose
    // subject is Ukrainian and whose body is English is a worse bug than the one this replaces.
    internal static (string Subject, string Body, string? Html) Render(
        NotificationRequest notification, IEmailTemplateResolver templates, IEmailLetterComposer letters)
    {
        using var culture = NotificationCulture.Render();

        var (subject, body) = templates.Resolve(notification.TemplateKey, notification.Parameters);

        // #4124 — the HTML half of the message (the EmailLetter shell). An ADDITION to the plain text, never
        // a replacement: `null` here means the letter could not be built (no base URL configured, or a
        // template key the shell has no mood for) and the message goes out exactly as it did before, rather
        // than not going out.
        var html = letters.Compose(notification.TemplateKey, subject, body, notification.Parameters);

        // D42-E2 — the heading is the letter's headline (composed above); the message's Subject header adds the matter after it.
        return (EmailLetterSubject.Of(subject, notification.Parameters), body, html);
    }

    // #4142 — the ВІДМОВА letter's only action is to answer it, so it is the one letter that carries a
    // Reply-To. `EmailLetterReplyTo` is the same call the composer chooses the postscript copy from, so the
    // header and the sentence asking for it can never disagree.
    //
    // Split out for the same reason DigestDispatchWorker.SendDigestAsync is: nothing else in the build can
    // see this wiring. Inline, dropping the last argument left every test in #4142 green while the letter
    // said «дайте відповідь» and carried no address to answer — the whole defect, reintroduced invisibly.
    internal static EmailMessage BuildMessage(
        string templateKey, string address, string subject, string body, string? html, EmailOptions options, string? fromName = null) =>
        new(address, subject, body, html, EmailLetterReplyTo.For(templateKey, options), fromName);

    // `actor:<guid>` → the PERSON's own account address. `client:<guid>` → the address the studio holds for
    // them. Both parsed by the shared RecipientRef (#2671) — this method and the Telegram worker's twin
    // used to hand-roll the split, and disagreed even on case sensitivity, which is how one channel could
    // accept a ref the other silently refused.
    private static async Task<string?> ResolveAddressAsync(
        NotificationRequest notification, IServiceProvider sp, CancellationToken cancellationToken)
    {
        // #3915 — an address captured when the notification was REQUESTED wins over anything this method
        // could look up now. The case it exists for is the confirmation that an account deletion was
        // carried out: the account this method would otherwise read the address from is the thing that
        // was deleted, so resolving at send time is a lookup that has to fail. Only the handler that
        // needs it sets the key, and the row drops it as soon as delivery is over.
        if (notification.Parameters.TryGetValue(NotificationParameterKeys.RecipientAddress, out var captured)
            && !string.IsNullOrWhiteSpace(captured))
        {
            return captured;
        }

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
        var client = await clients
            .FindAsync(new ClientId(recipient.Id), studio, cancellationToken)
            .ConfigureAwait(false);

        // An erased client has no address to write to, and that is the point of erasing them (#2369).
        return client is null || client.IsErased || string.IsNullOrWhiteSpace(client.Email)
            ? null
            : client.Email;
    }
}
