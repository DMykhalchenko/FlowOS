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
/// #4631 — the 14-day trial ended with no confirmed payment method. Nobody chose to leave; the trial simply
/// ran out unpaid, and until this the only place a subject learned that was by opening Settings.
/// </summary>
public sealed class SubscriptionTrialExpiredNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionTrialExpiredNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionTrialExpiredNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionTrialExpired).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.TrialExpired;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<TrialExpiredPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_trial_expired_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken, isRequeue: message.WasRequeued)
            .ConfigureAwait(false);
    }

    private sealed record TrialExpiredPayload(GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
