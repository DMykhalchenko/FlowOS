// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #4631 — a recurring charge failed. Tells the subject before Suspend, carrying the amount that failed and
/// the next retry date (per the #3890 lesson: data-carrying copy, not a bare "your charge failed" with
/// nothing to act on), so PastDue is not silent.
/// </summary>
public sealed class SubscriptionChargeFailedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly ILogger<SubscriptionChargeFailedNotificationHandler> _logger;

    public SubscriptionChargeFailedNotificationHandler(
        ISubscriptionRepository subscriptions,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionChargeFailedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
        _subscriptions = subscriptions;
        _logger = logger;
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionChargeFailed).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.ChargeFailed;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ChargeFailedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_charge_failed_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        // Re-read the aggregate rather than trusting the event alone — RecordChargeFailure has already
        // armed NextChargeAt (or, on the final attempt, cleared it and suspended) by the time this drains,
        // and Period/Plan/Discount are not on the event at all (mirrors OverSettledOrderHostAlertHandler
        // re-reading the order's settlements instead of trusting the triggering payment's own amount).
        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        if (subscription is null)
        {
            _logger.LogWarning(
                "SubscriptionChargeFailed for subscription {SubscriptionId} but no matching row exists. Not retried.",
                payload.SubscriptionId.Value);
            return;
        }

        var listPrice = SubscriptionPlanPricing.PriceFor(subject.Kind, subscription.Period);
        var amount = subscription.Discount?.Apply(listPrice) ?? listPrice;

        var parameters = new Dictionary<string, string>
        {
            ["Price"] = PublicPriceDisplay.Format(amount.Kopecks),
            ["DunningAttempt"] = payload.DunningAttempt.ToString(CultureInfo.InvariantCulture),
        };

        // Suspend already ran inside RecordChargeFailure when this was the final attempt, so there is no
        // retry left to name — the SubscriptionSuspended notice (its own handler) carries the terminal copy
        // instead. Naming a "next attempt" here that will never come would be actively misleading.
        if (subscription.NextChargeAt is { } nextChargeAt)
        {
            // #4681 — the letter's own copy is rendered in the product default by the dispatch worker; a
            // date formatted in the process culture instead would be the single English string in a
            // Ukrainian letter. Same reasoning as WaitlistPromotedNotificationHandler's DeadlineAt.
            parameters["NextChargeAt"] = nextChargeAt.ToString("d MMMM, HH:mm", NotificationCulture.Of());
        }

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, parameters, cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record ChargeFailedPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At, int DunningAttempt);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
