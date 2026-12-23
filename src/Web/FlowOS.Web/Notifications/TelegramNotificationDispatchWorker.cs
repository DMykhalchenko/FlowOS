// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Presentation;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Web.Telegram;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

// Polls NotificationRequest rows in Requested/retry-eligible-Failed state for the Telegram channel
// and delivers them via INotificationSender. This is the only place Notifications and Telegram are
// composed together — a Web-layer composition, matching the pattern PractitionerScheduleClient uses
// for Scheduling+Practitioner (#1904) — module Application projects never reference each other directly.
internal sealed class TelegramNotificationDispatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private const int MaxRetryCount = 3;
    private const int BatchSize = 25;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TelegramNotificationDispatchWorker> _logger;

    public TelegramNotificationDispatchWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<TelegramNotificationDispatchWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // The gap is measured AFTER the cycle, as it was before: a batch of 25 sends that overruns thirty
    // seconds against a slow Bot API must not be followed by another with no pause — the Bot API is rate
    // limited, and back-to-back cycles are how a dispatcher earns a 429.
    protected override WorkerPacing Pacing => WorkerPacing.AfterTick;

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var notifications = scope.ServiceProvider.GetRequiredService<INotificationRepository>();

        var due = await notifications.GetDueForDeliveryAsync(
            NotificationChannel.Telegram, MaxRetryCount, BatchSize, cancellationToken);

        if (due.Count == 0) return;

        var bindings = scope.ServiceProvider.GetRequiredService<ITelegramIdentityBindingRepository>();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var sender = scope.ServiceProvider.GetRequiredService<INotificationSender>();
        var markSent = scope.ServiceProvider.GetRequiredService<MarkNotificationSentHandler>();
        var markFailed = scope.ServiceProvider.GetRequiredService<MarkNotificationFailedHandler>();
        var markUndeliverable = scope.ServiceProvider.GetRequiredService<MarkNotificationUndeliverableHandler>();
        var platform = new PlatformTelegramRoute(
            scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Telegram.Application.Ports.IPlatformTelegramBindingRepository>(),
            scope.ServiceProvider.GetRequiredService<FlowOS.Web.Telegram.IPlatformTelegramBotSender>(),
            scope.ServiceProvider.GetRequiredService<ITelegramMessageTemplateResolver>());

        var sentCount = 0;
        var failedCount = 0;

        foreach (var notification in due)
        {
            try
            {
                // D22-R4 — a fallback of a push that was delivered is not sent.
                if (await FallbackGate.HandledAsync(notification, scope.ServiceProvider, null, cancellationToken)) continue;

                var outcome = await ProcessOneAsync(
                    notification, bindings, clients, sender, markSent, markFailed, markUndeliverable, _logger, cancellationToken,
                    platform: platform, personalLink: (n, ct) => PersonalLinkAsync(n, scope.ServiceProvider, ct));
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
        IClientRepository clients,
        INotificationSender sender,
        MarkNotificationSentHandler markSent,
        MarkNotificationFailedHandler markFailed,
        MarkNotificationUndeliverableHandler markUndeliverable,
        ILogger logger,
        CancellationToken cancellationToken,
        TimeProvider? clock = null,
        PlatformTelegramRoute? platform = null,
        Func<NotificationRequest, CancellationToken, Task<string?>>? personalLink = null)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetryOnPermanentFailure = notification.RetryCount + 1 < MaxRetryCount;

        var actor = await ResolveActorAsync(notification, clients, cancellationToken).ConfigureAwait(false);
        if (actor is null)
        {
            // The reference itself could not be resolved to anyone — a data problem, not "no address",
            // so this stays MarkFailed (#6412 only reclassifies the shape below, a known person with no
            // bound channel address).
            logger.LogInformation(
                "Telegram notification {NotificationId} failed: {FailureCode}",
                notification.Id, DomainErrorCodes.Notification.RecipientNotResolved);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, now, willRetryOnPermanentFailure),
                cancellationToken);
            return false;
        }

        // #3893 — shared with the REQUEST side (HostChannelReachability), so a handler cannot go back to
        // asking a weaker question than this one and writing rows that could only fail.
        //
        // DEC-366 — a Telegram binding here is a STUDIO's (its bot, its chat). A request with no studio has none, so it goes on to the
        // person's platform binding below (#12203) instead of reaching for a tenant it does not have.
        var binding = notification.TenantIdOrNull is { } studio
            ? await NotificationRecipientReach.DeliverableTelegramBindingAsync(studio, actor.Value, bindings, cancellationToken)
            : null;
        if (binding?.TelegramChatId is not { } chatId)
        {
            // #12203 — no studio binding: the person's own platform-bot chat, the Telegram they signed in with (D52-X63g).
            var platformChat = platform is null
                ? null
                : await NotificationRecipientReach.DeliverablePlatformTelegramChatAsync(
                    actor.Value, platform.Bindings, platform.Bot.IsConfigured, cancellationToken).ConfigureAwait(false);
            if (platformChat is { } personalChat)
            {
                return await SendThroughPlatformAsync(
                    notification, personalChat, actor.Value, platform!, markSent, markFailed, logger, attemptKey, willRetryOnPermanentFailure, now, personalLink, cancellationToken)
                    .ConfigureAwait(false);
            }

            // #6412 — the person IS known; they simply have no Telegram address bound. Same shape as
            // Email's "address is null": expected, never retried, never MarkFailed.
            logger.LogInformation(
                "Telegram notification {NotificationId} is undeliverable: {ReasonCode}",
                notification.Id, DomainErrorCodes.Notification.RecipientHasNoAddress);
            await markUndeliverable.HandleAsync(new MarkNotificationUndeliverableCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                DomainErrorCodes.Notification.RecipientHasNoAddress, now),
                cancellationToken);
            return false;
        }

        var buttons = ButtonsFor(notification);
        if (await MintAsync(notification, personalLink, logger, cancellationToken).ConfigureAwait(false) is { } link)
            buttons = [.. buttons ?? [], TelegramButton.Link(TelegramTemplateKeys.ButtonMyBooking, link)];

        TelegramSendResult result;
        try
        {
            result = await sender.SendAsync(
                notification.TenantId, chatId, notification.TemplateKey, binding.LanguageCode, cancellationToken,
                notification.Parameters, buttons);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            // AUD-NOTI-019 — only MarkFailed advances RetryCount; an exception left to reach the tick-level catch would
            // re-select this row every cycle with no ceiling.
            logger.LogWarning(ex,
                "Telegram notification {NotificationId} failed: {FailureCode} (willRetry={WillRetry})",
                notification.Id, DomainErrorCodes.Notification.DeliveryFailed, willRetryOnPermanentFailure);
            await markFailed.HandleAsync(new MarkNotificationFailedCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                DomainErrorCodes.Notification.DeliveryFailed, now, willRetryOnPermanentFailure),
                cancellationToken);
            return false;
        }

        if (result.Success)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey,
                result.ProviderMessageId ?? notification.Id.ToString(), now),
                cancellationToken);
            return true;
        }

        logger.LogInformation(
            "Telegram notification {NotificationId} failed: {FailureCode} (willRetry={WillRetry})",
            notification.Id, DomainErrorCodes.Notification.DeliveryFailed, willRetryOnPermanentFailure);
        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantIdOrNull, attemptKey,
            DomainErrorCodes.Notification.DeliveryFailed, now, willRetryOnPermanentFailure),
            cancellationToken);
        return false;
    }

    // DEC-338 / D42-T1 (#7627) — the confirmation of a booking offers its cancel (the bot then asks «Точно?»). The booking id is the notification's correlation key
    // (BookingConfirmedNotificationHandler); any other template, or a key that is not an id, carries no button. The platform bot's chat has no cancel handler, so this
    // is used on the studio bot's path only.
    internal static IReadOnlyList<TelegramButton>? ButtonsFor(NotificationRequest notification)
    {
        if (!Guid.TryParse(notification.CorrelationKey, out var id))
            return null;

        if (notification.TemplateKey == BookingConfirmedTemplateKey)
            return [TelegramButton.Callback(TelegramTemplateKeys.ButtonCancelBooking, $"booking:cancel:{id}")];

        // The promoted notice: the seat, and the way there when the class has an address (RouteUrl is built where the notice is requested).
        if (notification.TemplateKey == TelegramTemplateKeys.WaitlistPromoted)
        {
            var buttons = new List<TelegramButton> { TelegramButton.Callback(TelegramTemplateKeys.ButtonTakeSeat, $"waitlist:take:{id}") };
            if (notification.Parameters.TryGetValue(RouteUrlParameter, out var url) && Uri.TryCreate(url, UriKind.Absolute, out _))
                buttons.Add(TelegramButton.Link(TelegramTemplateKeys.ButtonRoute, url));
            return buttons;
        }

        return null;
    }

    // #10533 (owner 23.12) — the personal link of a booking goes to a person with an account and a bound chat, and only there: it is minted at the moment of sending and never written
    // into the notification row, so no copy of it is stored. A failure costs the link, never the confirmation.
    private static async Task<string?> MintAsync(
        NotificationRequest notification, Func<NotificationRequest, CancellationToken, Task<string?>>? personalLink, ILogger logger, CancellationToken cancellationToken)
    {
        if (personalLink is null || notification.TemplateKey != BookingConfirmedTemplateKey)
            return null;

        try
        {
            return await personalLink(notification, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning(ex, "Telegram notification {NotificationId}: no personal link, sent without it", notification.Id);
            return null;
        }
    }

    // Telegram refuses a button that is not an https address, and a refused button would lose the whole message.
    private static async Task<string?> PersonalLinkAsync(NotificationRequest notification, IServiceProvider services, CancellationToken cancellationToken)
    {
        var origin = PublicOrigin.Configured(services.GetRequiredService<IConfiguration>());
        if (origin?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) != true
            || notification.TenantIdOrNull is not { } studio
            || !Guid.TryParse(notification.CorrelationKey, out var bookingId))
            return null;

        var token = await services.GetRequiredService<IssueBookingPersonalLinkHandler>()
            .HandleIfNoneAsync(new IssueBookingPersonalLinkCommand(studio, new BookingId(bookingId)), cancellationToken).ConfigureAwait(false);
        return token is null ? null : $"{origin}/b/{token}";
    }

    internal const string RouteUrlParameter = "RouteUrl";

    private const string BookingConfirmedTemplateKey = "booking.confirmed";

    private static async Task<bool> SendThroughPlatformAsync(
        NotificationRequest notification,
        long chatId,
        PlatformActorId actorId,
        PlatformTelegramRoute platform,
        MarkNotificationSentHandler markSent,
        MarkNotificationFailedHandler markFailed,
        ILogger logger,
        string attemptKey,
        bool willRetryOnPermanentFailure,
        DateTimeOffset now,
        Func<NotificationRequest, CancellationToken, Task<string?>>? personalLink,
        CancellationToken cancellationToken)
    {
        // The platform binding carries no language of its own: the product's notification culture, as an e-mail is rendered.
        var text = platform.Templates.Resolve(notification.TemplateKey, NotificationCulture.Of().Name, notification.Parameters);
        // The platform bot sends plain text, so the link goes under it.
        if (text is not null && await MintAsync(notification, personalLink, logger, cancellationToken).ConfigureAwait(false) is { } link)
            text = $"{text}\n{link}";
        var outcome = text is null
            ? PlatformTelegramSendOutcome.Failed
            : await platform.Bot.SendReportingAsync(chatId, text, cancellationToken).ConfigureAwait(false);

        if (outcome == PlatformTelegramSendOutcome.Sent)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantIdOrNull, attemptKey, notification.Id.ToString(), now),
                cancellationToken);
            return true;
        }

        // #12495 — Telegram says this chat cannot be written to: the person never started the bot, deleted the chat or blocked it. A retry repeats it and so does the
        // next notification, so the binding stops being a route (the reach check no longer requests the channel) and this row is the last attempt. They bind again to
        // get it back.
        if (outcome == PlatformTelegramSendOutcome.ChatGone)
        {
            willRetryOnPermanentFailure = false;
            var gone = (await platform.Bindings.ListActiveByActorAsync(actorId, cancellationToken).ConfigureAwait(false))
                .Where(b => b.TelegramChatId == chatId).ToList();
            foreach (var binding in gone)
                binding.Revoke(now);
            if (gone.Count > 0)
            {
                await platform.Bindings.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                logger.LogInformation("Telegram chat of a platform binding is gone; {Count} binding(s) revoked (notification {NotificationId}).", gone.Count, notification.Id);
            }
        }

        logger.LogInformation(
            "Telegram notification {NotificationId} failed on the platform bot: {FailureCode} (willRetry={WillRetry})",
            notification.Id, DomainErrorCodes.Notification.DeliveryFailed, willRetryOnPermanentFailure);
        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantIdOrNull, attemptKey,
            DomainErrorCodes.Notification.DeliveryFailed, now, willRetryOnPermanentFailure),
            cancellationToken);
        return false;
    }

    // Both kinds of recipient reach the SAME binding, because a binding names a person (#2671).
    //
    // `actor:<guid>` IS the person — the only form a teacher or a host can be addressed by, since they
    // hold no CRM client. `client:<guid>` is the studio's own row for one of its customers, so it is
    // resolved THROUGH to the person behind it. That direction is the one that works: a client always has
    // an actor to point at, while an actor need not have a client — which is precisely what the old
    // client-only lookup got backwards.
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
