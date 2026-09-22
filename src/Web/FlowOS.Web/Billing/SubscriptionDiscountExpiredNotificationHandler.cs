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
/// #4631 — a period-limited discount ran its course. The subject should not learn their price changed only
/// by re-reading a future invoice.
/// </summary>
public sealed class SubscriptionDiscountExpiredNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionDiscountExpiredNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionDiscountExpiredNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionDiscountExpired).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.DiscountExpired;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DiscountExpiredPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_discount_expired_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    private sealed record DiscountExpiredPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
