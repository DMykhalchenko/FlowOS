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
/// DEC-320 (#7583) — an operator gave a subscription behind on payment its one «відстрочка». The subject is told how many days and the day it runs
/// to, the same data-carrying rule <see cref="SubscriptionTrialExtendedNotificationHandler"/> follows (#3890): a letter that says «є відстрочка»
/// without the date leaves the subject to open Settings to learn how long they have.
/// </summary>
public sealed class SubscriptionGraceGrantedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    public SubscriptionGraceGrantedNotificationHandler(
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionGraceGrantedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
    }

    public override string EventType => typeof(SubscriptionGraceGranted).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.GraceGranted;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<GraceGrantedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_grace_granted_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        var parameters = new Dictionary<string, string>
        {
            ["Days"] = payload.Days.ToString(CultureInfo.InvariantCulture),
            // The letter renders in the product default culture, not the process one.
            ["GraceUntil"] = payload.GraceUntil.ToString("d MMMM", NotificationCulture.Of()),
        };

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.At, parameters, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GraceGrantedPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, int Days, DateTimeOffset GraceUntil, DateTimeOffset At);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);
}
