// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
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
/// #5985/DEC-140 — an operator extended a trial once, in the subject's favour, without being asked. Carries
/// the new end date so the subject knows exactly how much runway they have, the same #3890 data-carrying
/// rule <see cref="SubscriptionChargeFailedNotificationHandler"/> already follows.
/// </summary>
public sealed class SubscriptionTrialExtendedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionTrialExtendedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionTrialExtendedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionTrialExtended).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.TrialExtended;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<TrialExtendedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_trial_extended_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        var parameters = new Dictionary<string, string>
        {
            ["Days"] = payload.Days.ToString(CultureInfo.InvariantCulture),
            // The letter renders in the product default culture, not the process one — same reasoning as
            // SubscriptionChargeFailedNotificationHandler's NextChargeAt.
            ["NewTrialEndsAt"] = payload.NewTrialEndsAt.ToString("d MMMM", NotificationCulture.Of()),
        };

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, parameters, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record TrialExtendedPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, int Days, DateTimeOffset NewTrialEndsAt, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
