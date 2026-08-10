using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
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
internal sealed class MessengerNotificationDispatchWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);
    private const int MaxRetryCount = 3;
    private const int BatchSize = 25;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MessengerNotificationDispatchWorker> _logger;

    public MessengerNotificationDispatchWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<MessengerNotificationDispatchWorker> logger)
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
                _logger.LogError(ex, "Error during Messenger notification dispatch cycle");
            }

            await Task.Delay(PollInterval, stoppingToken);
        }
    }

    private async Task RunCycleAsync(CancellationToken cancellationToken)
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

        var sentCount = 0;
        var failedCount = 0;

        foreach (var notification in due)
        {
            try
            {
                var outcome = await ProcessOneAsync(
                    notification, bindings, pages, templates, clients, sender, markSent, markFailed, cancellationToken);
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
        CancellationToken cancellationToken)
    {
        var attemptKey = $"{notification.Id}:{notification.RetryCount + 1}";
        var willRetryOnTransientFailure = notification.RetryCount + 1 < MaxRetryCount;

        var actor = await ResolveActorAsync(notification, clients, cancellationToken).ConfigureAwait(false);
        if (actor is null)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, willRetryOnTransientFailure, cancellationToken);
        }

        var candidates = await ResolveActiveBindingsAsync(notification, actor.Value, bindings, cancellationToken)
            .ConfigureAwait(false);
        if (candidates.Count == 0)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Notification.RecipientNotResolved, willRetryOnTransientFailure, cancellationToken);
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
        var chosen = await ChooseDeliverableAsync(notification, candidates, pages, cancellationToken)
            .ConfigureAwait(false);
        if (chosen is null)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Messenger.PageNotConnected, willRetryOnTransientFailure, cancellationToken);
        }

        var binding = chosen;
        var template = templates.Resolve(notification.TemplateKey, binding.LocaleCode ?? "en");
        if (template is null)
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Messenger.TemplateNotApproved, willRetryOnTransientFailure, cancellationToken);
        }

        // The one thing about the messaging window that IS decidable here — and it is a statement about
        // the TAG, not about the clock.
        //
        // MetaGraphMessengerSender posts `messaging_type: MESSAGE_TAG` on every send, and a tag is what
        // carries a message across the 24h standard-messaging window. So a tag Meta does not recognise
        // (including the empty string MessengerTemplateDefinitionOptions defaults to) is rejected whether
        // the person wrote in a minute ago or never — checking it here saves a round-trip that can only
        // fail, and names the real remedy: fix the template's configured tag.
        //
        // There is deliberately NO LastMessageAtUtc comparison. With this adapter it could not change any
        // outcome: a recognised tag is accepted outside the window, and an unrecognised one is refused
        // inside it. Nothing writes LastMessageAtUtc yet either — the inbound webhook that will is #3858 —
        // so a clock-based gate today would refuse in-window recipients while telling them, in as many
        // words, that 24 hours have passed since a message they did send. `messenger.outside_messaging_window`
        // is therefore reported only where it is actually observed: from Meta's own error 10, mapped below.
        if (!MessengerMessageTags.IsRecognised(template.MessageTag))
        {
            return await FailAsync(markFailed, notification, attemptKey,
                DomainErrorCodes.Messenger.TemplateNotApproved, willRetryOnTransientFailure, cancellationToken);
        }

        var result = await sender.SendAsync(
            notification.TenantId, binding.PageScopedUserId, binding.PageId, binding.Surface,
            notification.TemplateKey, binding.LocaleCode, cancellationToken);

        if (result.Success)
        {
            await markSent.HandleAsync(new MarkNotificationSentCommand(
                notification.Id, notification.TenantId, attemptKey,
                result.ProviderMessageId ?? notification.Id.ToString(), DateTimeOffset.UtcNow),
                cancellationToken);
            return true;
        }

        return await FailAsync(markFailed, notification, attemptKey,
            MapFailure(result.FailureReason), willRetryOnTransientFailure, cancellationToken);
    }

    // Each provider reason keeps its own code rather than collapsing into DeliveryFailed, because the
    // remedies differ (see DomainErrorCodes.Messenger).
    //
    // WillRetry is reported the same way for all of them, and it is NOT a policy choice: it states
    // whether another attempt will actually happen, and GetDueForDeliveryAsync decides that on
    // `Status == Failed && RetryCount < maxRetryCount` alone — it never reads WillRetry. So a row marked
    // `willRetry: false` is re-polled 30 seconds later regardless, and claiming otherwise would tell the
    // person in the notification centre that nothing further is coming while it is (#3672 — that flag
    // exists precisely to answer that question honestly). Making these codes genuinely terminal needs a
    // change in the Notifications module, filed separately.
    private static string MapFailure(MessengerSendFailureReason? reason) => reason switch
    {
        MessengerSendFailureReason.PageNotConnected => DomainErrorCodes.Messenger.PageNotConnected,
        MessengerSendFailureReason.OutsideWindow => DomainErrorCodes.Messenger.OutsideMessagingWindow,
        MessengerSendFailureReason.TemplateNotApproved => DomainErrorCodes.Messenger.TemplateNotApproved,
        _ => DomainErrorCodes.Notification.DeliveryFailed,
    };

    private static async Task<bool> FailAsync(
        MarkNotificationFailedHandler markFailed,
        NotificationRequest notification,
        string attemptKey,
        string failureCode,
        bool willRetry,
        CancellationToken cancellationToken)
    {
        await markFailed.HandleAsync(new MarkNotificationFailedCommand(
            notification.Id, notification.TenantId, attemptKey, failureCode, DateTimeOffset.UtcNow, willRetry),
            cancellationToken);
        return false;
    }

    // Unlike Telegram's binding, a Messenger binding is keyed on (page, surface) as well as the person,
    // so FindActiveByActorIdAsync needs a page and surface the dispatcher does not have: which Page a
    // notification goes out on is a property of the BINDING, not of the notification. So the actor's
    // bindings are read and the deliverable one chosen here.
    //
    // Status is filtered explicitly rather than trusted from the query name — #3858 appends a Pending
    // status to MessengerBindingStatus, and a Pending binding has no deliverable PSID.
    //
    // Ordered newest-first because FindAllForActorAsync has no OrderBy: a person bound on both Facebook
    // and Instagram would otherwise be addressed on whichever row Postgres happened to return first, and
    // that can differ between two calls for the same notification.
    private static async Task<IReadOnlyList<MessengerIdentityBinding>> ResolveActiveBindingsAsync(
        NotificationRequest notification,
        PlatformActorId actor,
        IMessengerIdentityBindingRepository bindings,
        CancellationToken cancellationToken)
    {
        var all = await bindings
            .FindAllForActorAsync(notification.TenantId, actor, cancellationToken)
            .ConfigureAwait(false);

        return [.. all
            .Where(b => b.Status == MessengerBindingStatus.Active && !string.IsNullOrWhiteSpace(b.PageScopedUserId))
            .OrderByDescending(b => b.ActivatedAtUtc)];
    }

    // Falls through to the next binding rather than failing on the first: a person bound on two surfaces
    // whose studio connected only one of them is reachable, and picking the unreachable row first is an
    // accident of ordering, not a delivery decision.
    private static async Task<MessengerIdentityBinding?> ChooseDeliverableAsync(
        NotificationRequest notification,
        IReadOnlyList<MessengerIdentityBinding> candidates,
        IMessengerPageConnectionRepository pages,
        CancellationToken cancellationToken)
    {
        foreach (var candidate in candidates)
        {
            var connection = await pages
                .FindAsync(notification.TenantId, candidate.PageId, candidate.Surface, cancellationToken)
                .ConfigureAwait(false);

            if (connection is not null && connection.Status != MessengerPageConnectionStatus.Disconnected)
                return candidate;
        }

        return null;
    }

    // Both kinds of recipient reach the SAME binding, because a binding names a person (#2671).
    //
    // `actor:<guid>` IS the person — the only form a teacher or a host can be addressed by, since they
    // hold no CRM client. `client:<guid>` is the studio's own row for one of its customers, so it is
    // resolved THROUGH to the person behind it.
    private static async Task<PlatformActorId?> ResolveActorAsync(
        NotificationRequest notification, IClientRepository clients, CancellationToken cancellationToken)
    {
        if (!RecipientRef.TryParse(notification.RecipientRef, out var recipient))
            return null;

        if (recipient.IsActor)
            return new PlatformActorId(recipient.Id);

        var client = await clients
            .FindAsync(new ClientId(recipient.Id), notification.TenantId, cancellationToken)
            .ConfigureAwait(false);

        // An erased client has no person to deliver to any more, and that is the point of erasing them (#2369).
        return client is null || client.IsErased ? null : client.LinkedActorId;
    }
}
