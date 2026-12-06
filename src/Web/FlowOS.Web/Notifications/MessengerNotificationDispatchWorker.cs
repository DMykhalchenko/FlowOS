// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// Polls NotificationRequest rows in Requested/retry-eligible-Failed state for the Messenger channel
// and delivers them via IMessengerSender (#3710). Mirrors TelegramNotificationDispatchWorker: the
// only place Notifications and Messenger are composed together is here, in the Web layer — module
// Application projects never reference each other directly (#1904).
//
// The batch is polled per channel, so a tenant whose Messenger delivery is degraded or unconfigured
// cannot affect that same tenant's Email/Telegram/InApp notifications: those sit in other batches,
// dispatched by other workers.
internal sealed class MessengerNotificationDispatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private const int MaxRetryCount = 3;
    private const int BatchSize = 25;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MessengerNotificationDispatchWorker> _logger;

    public MessengerNotificationDispatchWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<MessengerNotificationDispatchWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Same reason as TelegramNotificationDispatchWorker: the interval is an idle gap after the cycle, so
    // an overrunning batch of external sends cannot repeat back-to-back.
    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();

        var due = await notifications.GetDueForDeliveryAsync(
            NotificationChannel.Messenger, MaxRetryCount, BatchSize, cancellationToken);

        if (due.Count == 0) return;

        var bindings = scope.ServiceProvider.GetRequiredService<IMessengerIdentityBindingRepository>();
        var pages = scope.ServiceProvider.GetRequiredService<IMessengerPageConnectionRepository>();
        var templates = scope.ServiceProvider.GetRequiredService<IMessengerTemplateRegistry>();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var sender = scope.ServiceProvider.GetRequiredService<IMessengerSender>();
        var markSent = scope.ServiceProvider.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = scope.ServiceProvider.GetRequiredService<MarkNotificationFailedHandler>();
        var markUndeliverable = scope.ServiceProvider.GetRequiredService<MarkNotificationUndeliverableHandler>();
        var markPageDegraded = scope.ServiceProvider.GetRequiredService<MarkMessengerPageDegradedHandler>();
        var markPageHealthy = scope.ServiceProvider.GetRequiredService<MarkMessengerPageHealthyHandler>();
        var platform = new PlatformMessengerDelivery(
            scope.ServiceProvider.GetRequiredService<IPlatformMessengerBindingRepository>(),
            scope.ServiceProvider.GetRequiredService<IPlatformMessengerSender>(),
            scope.ServiceProvider.GetRequiredService<PlatformMessengerOptions>());

        var sentCount = 0;
        var failedCount = 0;

        foreach (var notification in due)
        {
            try
            {
                // D22-R4 — a fallback of a push that was delivered is not sent.
                if (await FallbackGate.HandledAsync(notification, scope.ServiceProvider, null, cancellationToken)) continue;

                var outcome = await ProcessOneAsync(
                    notification, bindings, pages, templates, clients, sender, markSent, markFailed,
                    markUndeliverable, markPageDegraded, markPageHealthy, platform, _logger, cancellationToken);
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
            "Messenger notification dispatch cycle: {Processed} processed, {Sent} sent, {Failed} failed",
            due.Count, sentCount, failedCount);
    }

    // Extracted for unit testing — exercises the per-item resolve/precheck/send/mark branching without
    // the BackgroundService loop or a real DI scope.
    internal static async Task<bool> ProcessOneAsync(
        NotificationRequest notification,
        IMessengerIdentityBindingRepository bindings,
        IMessengerPageConnectionRepository pages,
        IMessengerTemplateRegistry templates,
        IClientRepository clients,
        IMessengerSender sender,
        MarkNotificationSentHandler markSent,
        MarkNotificationFailedHandler markFailed,
        MarkNotificationUndeliverableHandler markUndeliverable,
        MarkMessengerPageDegradedHandler markPageDegraded,
        MarkMessengerPageHealthyHandler markPageHealthy,
        PlatformMessengerDelivery? platform,
        ILogger logger,
        CancellationToken cancellationToken,
        TimeProvider? clock = null)
    {
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetryOnTransientFailure = notification.RetryCount + 1 < MaxRetryCount;

        var actor = await ResolveActorAsync(notification, clients, cancellationToken).ConfigureAwait(false);
        if (actor is null)
        {
            // The reference itself could not be resolved to anyone — a data problem, not "no
            // address" (#6412 only reclassifies the shape below).
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, willRetryOnTransientFailure, logger, cancellationToken);
        }

        // #7121 / DEC-167 — the person's own binding on the platform Page comes FIRST. It has no tenant, so it
        // is found by the person alone. If the send there FAILS — a terminal dead PSID, but equally an expired
        // platform token or an outage — the studio-Page path below is still tried in the SAME attempt: a person
        // who is reachable some other way must not lose the notification because one Page is unwell. Only when
        // the studio path has nothing to offer either does the platform failure become the notification's.
        string? platformFailure = null;
        if (platform is not null)
        {
            var platformCandidates = await NotificationRecipientReach
                .DeliverablePlatformMessengerBindingsAsync(
                    actor.Value, platform.Bindings, platform.Options, cancellationToken)
                .ConfigureAwait(false);
            // Every binding in turn, most recently heard from first: Facebook failing (a closed window, a blocked
            // Page) must not stop Instagram being tried when the person is reachable there.
            foreach (var candidate in platformCandidates)
            {
                platformFailure = await SendViaPlatformAsync(
                    notification, candidate, templates, platform, markSent, attemptKey, logger, cancellationToken);
                if (platformFailure is null)
                    return true;
            }
        }

        // DEC-366 — the platform bot above is the only Messenger path for a person with no studio; the studio's own Pages and bindings need one.
        IReadOnlyList<MessengerIdentityBinding> candidates = notification.TenantIdOrNull is { } studio
            ? await NotificationRecipientReach
                .ActiveMessengerBindingsAsync(studio, actor.Value, bindings, cancellationToken)
                .ConfigureAwait(false)
            : [];
        if (candidates.Count == 0)
        {
            if (platformFailure is not null)
            {
                return await FailAsync(markFailed, notification, attemptKey,
                    platformFailure, willRetryOnTransientFailure, logger, cancellationToken);
            }

            // #6412 — the person IS known; they simply have no active Messenger binding. Same shape as
            // Email's "address is null": expected, never retried, never MarkFailed.
            return await UndeliverableAsync(markUndeliverable, notification, attemptKey,
                DomainErrorCodes.Notification.RecipientHasNoAddress, logger, cancellationToken);
        }

        // The tenant-level question, asked BEFORE the adapter so the studio gets the actionable answer
        // ("connect a Page") instead of a provider error that costs an HTTP call to obtain.
        //
        // Looked up by the binding's OWN PageId, not merely by tenant+surface. The two differ exactly when
        // a studio disconnects one Page and connects another: bindings still name the old Page, while a
        // tenant+surface lookup happily returns the new one — and the send then posts to the old Page's URL
        // carrying the new Page's token, which Meta rejects as a generic error. That is precisely the
        // vague answer this worker exists to replace.
        //
        // A Degraded connection is deliberately still attempted: degraded means the token last misbehaved,
        // not that delivery is impossible, and the adapter reports what actually happens.
        var chosen = await NotificationRecipientReach
            .ChooseDeliverableMessengerBindingAsync(notification.TenantId, candidates, pages, cancellationToken)
            .ConfigureAwait(false);
        if (chosen is null)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                platformFailure ?? DomainErrorCodes.Messenger.PageNotConnected,
                willRetryOnTransientFailure, logger, cancellationToken);
        }

        var binding = chosen;
        var template = templates.Resolve(notification.TemplateKey, binding.LocaleCode ?? "en", notification.Parameters);
        if (template is null)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Messenger.TemplateNotApproved, willRetryOnTransientFailure, logger, cancellationToken);
        }

        // #3861 landed the inbound-webhook write of LastMessageAtUtc (MessengerWebhookProcessor calls
        // UpdateLastMessageSeen on every inbound message), so the binding now carries a real signal for
        // this. Inside the window a standard RESPONSE send needs no tag at all; only OUTSIDE it does the
        // send depend on a tag Meta recognises — MetaGraphMessengerSender posts MESSAGE_TAG + the
        // template's tag there, and a tag it does not recognise (including the empty string
        // MessengerTemplateDefinitionOptions defaults to) is rejected whether checked here or by Meta.
        // Checking it here, on the out-of-window path only, saves a round-trip that can only fail and
        // names the real remedy: fix the template's configured tag. `messenger.outside_messaging_window`
        // is reported where it is actually observed: from Meta's own error 10, mapped below.
        var isWithinMessagingWindow = binding.IsWithinMessagingWindow(DateTimeOffset.UtcNow);
        if (!isWithinMessagingWindow && !MessengerMessageTags.IsRecognised(template.MessageTag))
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Messenger.TemplateNotApproved, willRetryOnTransientFailure, logger, cancellationToken);
        }

        MessengerSendResult result;
        try
        {
            result = await sender.SendAsync(
                notification.TenantId, binding.PageScopedUserId, binding.PageId, binding.Surface,
                notification.TemplateKey, binding.LocaleCode, isWithinMessagingWindow, cancellationToken,
                notification.Parameters);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // AUD-NOTI-019 — only MarkFailed advances RetryCount; an exception left to reach the tick-level catch would
            // re-select this row every cycle with no ceiling.
            logger.LogWarning(ex, "Messenger send for notification {NotificationId} threw.", notification.Id);
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Notification.DeliveryFailed, willRetryOnTransientFailure, logger, cancellationToken, clock);
        }

        if (result.Success)
        {
            // #5024 — a send only ever reaches a Degraded connection because it is still attempted (see
            // the comment above), so a send that gets through IS the recovery signal. Idempotent when the
            // connection was already healthy.
            await markPageHealthy.HandleAsync(
                new MarkMessengerPageHealthyCommand(notification.TenantId, binding.PageId, binding.Surface),
                cancellationToken);
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                result.ProviderMessageId ?? notification.Id.ToString(), DateTimeOffset.UtcNow),
                cancellationToken);
            return true;
        }

        // #5024 — only ProviderError is a connection-health signal. PageNotConnected/OutsideWindow/
        // TemplateNotApproved are precondition failures the pre-send checks above already caught (or a
        // late race with one), not evidence the Page's own token/session is misbehaving.
        if (result.FailureReason == MessengerSendFailureReason.ProviderError)
        {
            await markPageDegraded.HandleAsync(
                new MarkMessengerPageDegradedCommand(
                    notification.TenantId, binding.PageId, binding.Surface,
                    result.ProviderErrorCode ?? "meta_error"),
                cancellationToken);
        }

        return await FailAsync(markFailed, notification, attemptKey,
            MapFailure(result.FailureReason), willRetryOnTransientFailure, logger, cancellationToken);
    }

    // The platform-Page send (#7121). Same pre-checks as the studio path — template, the out-of-window tag —
    // and the same outcome mapping, with two differences that are the point: there is no Page connection to
    // mark Degraded or Healthy (the platform Page is configuration, its health is a health check's), and a
    // terminal failure on the recipient's PSID marks the BINDING Failed.
    //
    // Returns null once the notification is sent, otherwise the failure code — it does NOT mark the
    // notification failed itself, because the caller may still deliver it through the studio Page.
    private static async Task<string?> SendViaPlatformAsync(
        NotificationRequest notification,
        PlatformMessengerBinding binding,
        IMessengerTemplateRegistry templates,
        PlatformMessengerDelivery platform,
        MarkNotificationSentHandler markSent,
        string attemptKey,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var template = templates.Resolve(notification.TemplateKey, binding.LocaleCode ?? "en", notification.Parameters);
        if (template is null)
            return DomainErrorCodes.Messenger.TemplateNotApproved;

        var now = DateTimeOffset.UtcNow;
        var isWithinMessagingWindow = binding.IsWithinMessagingWindow(now);
        if (!isWithinMessagingWindow && !MessengerMessageTags.IsRecognised(template.MessageTag))
            return DomainErrorCodes.Messenger.TemplateNotApproved;

        MessengerSendResult result;
        try
        {
            result = await platform.Sender.SendAsync(
                binding.PageScopedUserId!, binding.PageId, binding.Surface, notification.TemplateKey,
                binding.LocaleCode, isWithinMessagingWindow, cancellationToken, notification.Parameters);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // AUD-NOTI-019 — same as the studio path: a throw becomes a failure code the caller records with MarkFailed.
            logger.LogWarning(ex, "Platform Messenger send for notification {NotificationId} threw.", notification.Id);
            return DomainErrorCodes.Notification.DeliveryFailed;
        }

        if (result.Success)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                result.ProviderMessageId ?? notification.Id.ToString(), DateTimeOffset.UtcNow),
                cancellationToken);
            return null;
        }

        // A dead PSID is a fact about the RECIPIENT — recorded on the binding so the next attempt and the
        // settings badge «помилка» know. A rate limit or an outage is not that, and is left alone.
        if (result.FailureReason == MessengerSendFailureReason.RecipientUnreachable)
        {
            binding.MarkFailed(DomainErrorCodes.Messenger.RecipientUnreachable, now);
            await platform.Bindings.SaveChangesAsync(cancellationToken);
        }

        // The platform Page has no connection row to mark Degraded, and no health check is wired yet, so a failure
        // that is the PAGE's (an expired token → meta_401, a rate limit, an outage) would otherwise repeat on every
        // attempt without a trace. The log line is the trace until a health check exists.
        if (result.FailureReason == MessengerSendFailureReason.ProviderError)
        {
            var detail = result.ProviderErrorDetail;
            var level = detail is { IsConfigurationFault: true } ? LogLevel.Error : LogLevel.Warning;
            logger.Log(
                level,
                "Platform Messenger send on {Surface} failed with {ProviderErrorCode} (notification {NotificationId}); "
                + "the platform Page's token or availability may be at fault. Meta said: {ProviderErrorDetail}",
                binding.Surface, result.ProviderErrorCode ?? "meta_error", notification.Id, detail?.ToString() ?? "no error envelope");
        }

        return MapFailure(result.FailureReason);
    }

    // Each provider reason keeps its own code rather than collapsing into DeliveryFailed, because the
    // remedies differ (see DomainErrorCodes.Messenger).
    //
    // WillRetry states whether another attempt will actually happen, and it is not a policy choice.
    // GetDueForDeliveryAsync honours it (#3862) — a row marked `willRetry: false` is not re-polled. Every call
    // site passes `willRetryOnTransientFailure`, computed from the retry ceiling alone (`RetryCount + 1 <
    // MaxRetryCount`); FailAsync then lowers it for a code that no retry within minutes can fix (IsFinal).
    // `outside_messaging_window` is the one decided so far (#10938); PageNotConnected and TemplateNotApproved
    // are still reported as retryable while the ceiling allows it — a studio can connect a Page, or a deploy
    // can approve a template, inside the retry window — and are not decided here.
    private static string MapFailure(MessengerSendFailureReason? reason) => reason switch
    {
        MessengerSendFailureReason.PageNotConnected => DomainErrorCodes.Messenger.PageNotConnected,
        MessengerSendFailureReason.OutsideWindow => DomainErrorCodes.Messenger.OutsideMessagingWindow,
        MessengerSendFailureReason.TemplateNotApproved => DomainErrorCodes.Messenger.TemplateNotApproved,
        MessengerSendFailureReason.RecipientUnreachable => DomainErrorCodes.Messenger.RecipientUnreachable,
        _ => DomainErrorCodes.Notification.DeliveryFailed,
    };

    // #10938 — Meta refuses a message outside the messaging window until the person writes again, so a retry a few minutes later
    // cannot succeed: the first attempt is the last (prod 2026-11-19, flowos-ops#2855: three attempts in a minute, the first two
    // logged willRetry=true).
    private static bool IsFinal(string failureCode) => failureCode == DomainErrorCodes.Messenger.OutsideMessagingWindow;

    private static async Task<bool> FailAsync(
        MarkNotificationFailedHandler markFailed,
        NotificationRequest notification,
        string attemptKey,
        string failureCode,
        bool willRetry,
        ILogger logger,
        CancellationToken cancellationToken,
        TimeProvider? clock = null)
    {
        willRetry = willRetry && !IsFinal(failureCode);
        logger.LogInformation(
            "Messenger notification {NotificationId} failed: {FailureCode} (willRetry={WillRetry})",
            notification.Id, failureCode, willRetry);
        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantIdOrNull, attemptKey, failureCode, (clock ?? TimeProvider.System).GetUtcNow(), willRetry),
            cancellationToken);
        return false;
    }

    // #6412 — the "no address at all" outcome, mirroring FailAsync's shape but with no retry verdict:
    // nothing will ever retry it, so there is nothing for WillRetry to say.
    private static async Task<bool> UndeliverableAsync(
        MarkNotificationUndeliverableHandler markUndeliverable,
        NotificationRequest notification,
        string attemptKey,
        string reasonCode,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        logger.LogInformation(
            "Messenger notification {NotificationId} is undeliverable: {ReasonCode}", notification.Id, reasonCode);
        await markUndeliverable.HandleAsync(new MarkNotificationUndeliverableCommand(
            notification.Id, notification.TenantIdOrNull, attemptKey, reasonCode, DateTimeOffset.UtcNow),
            cancellationToken);
        return false;
    }

    // #3893 — the reachability rules that used to live here now sit in NotificationRecipientReach, so the
    // REQUEST side (HostChannelReachability) asks the identical question before writing a row that could
    // only fail. See that class for why a copy would have been the bug coming back.

    private static async Task<PlatformActorId?> ResolveActorAsync(
        NotificationRequest notification, IClientRepository clients, CancellationToken cancellationToken)
    {
        if (!RecipientRef.TryParse(notification.RecipientRef, out var recipient))
            return null;

        return await NotificationRecipientReach
            .ResolveActorAsync(notification.TenantIdOrNull, recipient, clients, cancellationToken)
            .ConfigureAwait(false);
    }
}

// The platform-Page send dependencies the worker needs, bundled so ProcessOneAsync takes one nullable argument
// instead of three — and a caller with no platform Page passes null and keeps the studio-only behaviour.
internal sealed record PlatformMessengerDelivery(
    IPlatformMessengerBindingRepository Bindings,
    IPlatformMessengerSender Sender,
    PlatformMessengerOptions Options);
