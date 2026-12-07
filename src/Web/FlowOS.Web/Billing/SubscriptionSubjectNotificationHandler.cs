// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #4631 — the shared subject-resolution and dispatch every Subscription lifecycle notice needs. Until
/// this, the only place a subject ever learned their charge failed or their subscription was suspended was
/// by opening Settings and reading <c>SubscriptionSettingsBody.razor</c>'s state — a pull, never a push.
/// Same defect shape as #3871/#3872 (Booking/Payments), found a month later in Platform.
/// </summary>
/// <remarks>
/// A subscription's subject is discriminated (<see cref="SubscriptionSubject"/>): a Studio (keyed by
/// <see cref="TenantId"/>) or a solo Practitioner (keyed by <see cref="PlatformActorId"/>). Both resolve to
/// an actor-addressed <see cref="RecipientRef"/> — a Studio through its tenant's own Host account (the same
/// <see cref="ITenantHostResolver"/> the Payments host-alert family already uses), a Practitioner directly,
/// since the subject.Id already IS the actor id. <see cref="TenantId.Platform"/> stands in for
/// <see cref="RequestNotificationCommand"/>'s required TenantId on the Practitioner branch — there is no
/// tenant to name, and the command never routes on it for an actor-addressed recipient
/// (<c>RequestNotificationHandler.IsChannelConfiguredAsync</c> branches on <c>RecipientRef.IsActor</c>, not
/// on TenantId) — matching <c>PlatformAdminAlerter</c>'s precedent for the same shape.
/// </remarks>
public abstract class SubscriptionSubjectNotificationHandler : IOutboxEventHandler
{
    // Email reaches someone not currently looking at FlowOS; Telegram is the channel #4143's waitlist
    // precedent used for a time-sensitive personal notice; InApp puts it in the feed the subject already
    // checks. All three, unlike the Email/InApp-only host-alert family (#3782): those alerts have a screen
    // to fall back to (the studio's own Payments/Orders feed cell), a subscription lapse does not — Settings
    // is not a queue anyone browses, so the push IS the only surface until the subject looks for it.
    internal static readonly NotificationChannel[] Channels =
        [NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.InApp];

    internal const string StudioRoute = "/admin/settings?active=subscription";

    private readonly ITenantHostResolver _hostResolver;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger _logger;

    protected SubscriptionSubjectNotificationHandler(
        ITenantHostResolver hostResolver, RequestNotificationHandler requestNotification, ILogger logger)
    {
        _hostResolver = hostResolver;
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public abstract string EventType { get; }

    protected abstract string TemplateKey { get; }

    public abstract Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken);

    /// <param name="subject">Who to tell.</param>
    /// <param name="subscriptionId">The aggregate's own id — the correlation key's stable half.</param>
    /// <param name="at">
    /// When the transition happened — the correlation key's other half, so a LATER occurrence of the same
    /// transition on the same subscription (dunning → suspend → reactivate → dunning → suspend again) gets
    /// its own row rather than being read as a replay of the first one and silently swallowed.
    /// </param>
    /// <param name="parameters">Template substitution data — see #3890 (data-carrying copy, not a bare key).</param>
    protected async Task NotifySubjectAsync(
        SubscriptionSubject subject,
        Guid subscriptionId,
        DateTimeOffset at,
        IReadOnlyDictionary<string, string> parameters,
        CancellationToken cancellationToken,
        // #6053 — pass message.WasRequeued from the concrete override's HandleAsync.
        bool isRequeue = false)
    {
        var (tenantId, actorId) = subject.Kind switch
        {
            SubscriptionSubjectKind.Studio => (
                new TenantId(subject.Id),
                await _hostResolver.ResolveHostActorAsync(new TenantId(subject.Id), cancellationToken).ConfigureAwait(false)),
            SubscriptionSubjectKind.Practitioner => (TenantId.Platform, (PlatformActorId?)new PlatformActorId(subject.Id)),
            _ => throw new ArgumentOutOfRangeException(nameof(subject), subject.Kind, "platform.subscription.unknown_subject_kind"),
        };

        if (actorId is null)
        {
            _logger.LogWarning(
                "Subscription {SubscriptionId} (subject kind {Kind}) has no notifiable actor for {TemplateKey}. Not retried.",
                subscriptionId, subject.Kind, TemplateKey);
            return;
        }

        var recipient = RecipientRef.ForActor(actorId.Value.Value).ToString();
        var correlationKey = $"{subscriptionId}:{at:O}";

        // #4139 — the destination the dispatching handler already resolved, since the two subject kinds
        // land on different Settings pages and the template key alone cannot say which.
        var route = subject.Kind == SubscriptionSubjectKind.Studio
            ? StudioRoute
            : "/practitioner/settings?active=subscription";
        var withTarget = new Dictionary<string, string>(parameters) { [NotificationParameterKeys.TargetRoute] = route };

        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(tenantId, channel, TemplateKey, recipient, correlationKey, withTarget, IsRequeue: isRequeue),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery: a replay of this same transition's alert collides with the row the
                // first attempt wrote (unique on tenant/recipient/correlation/channel/template).
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the {TemplateKey} notification on channel {Channel} for subscription " +
                    "{SubscriptionId}: {Code}. Not retried — a rejection does not become acceptance.",
                    TemplateKey, channel, subscriptionId, ex.Message);
            }
        }
    }
}
