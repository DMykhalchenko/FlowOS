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
/// #4631 — dunning exhausted (or a billing suspension): Pro access just turned off, data preserved. The
/// terminal notice, distinct copy from ChargeFailed's warning — this is what actually happened, not what
/// might.
/// </summary>
public sealed class SubscriptionSuspendedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionSuspendedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionSuspendedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionSuspended).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.Suspended;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SuspendedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_suspended_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        // No amount/date to carry — nothing further is being charged. The reactivation route is attached by
        // the base dispatch (NotificationParameterKeys.TargetRoute), which is the notice's whole call to
        // action.
        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    private sealed record SuspendedPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
