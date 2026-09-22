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
/// #5985/DEC-140 — an operator asked the scheduler to retry a failed charge right now. The subject should
/// hear it from the product, not only see a new callback result appear with no context for why.
/// </summary>
public sealed class SubscriptionChargeRetryRequestedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionChargeRetryRequestedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionChargeRetryRequestedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionChargeRetryRequested).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.ChargeRetryRequested;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ChargeRetryRequestedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_charge_retry_requested_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record ChargeRetryRequestedPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
