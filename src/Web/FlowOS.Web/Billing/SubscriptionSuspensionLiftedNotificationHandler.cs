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
/// DEC-415 (#12388) — the operator lifted their own suspension; the subject is told. ReturnedTo rides the event as evidence of the state the row came back to, not as copy.
/// </summary>
public sealed class SubscriptionSuspensionLiftedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionSuspensionLiftedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionSuspensionLiftedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionSuspensionLifted).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.SuspensionLifted;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SuspensionLiftedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_suspension_lifted_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record SuspensionLiftedPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
