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
/// #5985/DEC-140 — an operator paused the automatic retry schedule (a reversible hold, not a status
/// change — access is unaffected). The subject is told so a paused retry does not read as a silent gap.
/// </summary>
public sealed class SubscriptionDunningStoppedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionDunningStoppedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionDunningStoppedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionDunningStopped).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.DunningStopped;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DunningStoppedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_dunning_stopped_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record DunningStoppedPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
