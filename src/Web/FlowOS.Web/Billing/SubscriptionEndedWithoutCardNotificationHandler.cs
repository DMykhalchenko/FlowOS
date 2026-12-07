// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #12093 / DEC-429 — a paid period ended because the card could no longer be charged. Sent like the lapsed trial's notice (ruling 03.12),
/// in its own words (owner 07.12): this period was paid, not a trial.
/// </summary>
public sealed class SubscriptionEndedWithoutCardNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionEndedWithoutCardNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionEndedWithoutCardNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType => typeof(SubscriptionEndedWithoutCard).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.EndedWithoutCard;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<EndedWithoutCardPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_ended_without_card_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    private sealed record EndedWithoutCardPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
