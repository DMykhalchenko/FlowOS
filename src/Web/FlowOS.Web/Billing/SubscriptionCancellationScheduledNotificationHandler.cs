// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #5985/DEC-140 — an operator scheduled a cancellation on the subject's own written request. Reuses the
/// SAME event <see cref="RequestSubscriptionCancellationHandler"/>'s self-service path raises
/// (<c>SubscriptionCancellationScheduled</c>); this consumer fires for BOTH origins, deliberately — access
/// ends the same way regardless of who initiated the request, and the subject is told either way.
/// </summary>
public sealed class SubscriptionCancellationScheduledNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionCancellationScheduledNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionCancellationScheduledNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionCancellationScheduled).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.CancellationScheduled;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CancellationScheduledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_cancellation_scheduled_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        var parameters = new Dictionary<string, string>
        {
            ["EffectiveAt"] = payload.EffectiveAt.ToString("d MMMM", NotificationCulture.Of()),
        };

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, parameters, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record CancellationScheduledPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, DateTimeOffset At, DateTimeOffset EffectiveAt);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
