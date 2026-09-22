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
/// #5985/DEC-140 — the mirror of <see cref="SubscriptionDunningStoppedNotificationHandler"/>: an operator
/// resumed a previously stopped retry schedule.
/// </summary>
public sealed class SubscriptionDunningRestartedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionDunningRestartedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionDunningRestartedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionDunningRestarted).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.DunningRestarted;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DunningRestartedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_dunning_restarted_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, new Dictionary<string, string>(), cancellationToken)
            .ConfigureAwait(false);
    }

    // DunningAttempt rides the event but has no template placeholder — it is audit/consumer evidence that
    // this is a resume, not a reset (SubscriptionDunningRestarted's own doc comment), not subject-facing copy.
    private sealed record DunningRestartedPayload(GuidValue SubscriptionId, SubjectPayload Subject, int DunningAttempt, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
