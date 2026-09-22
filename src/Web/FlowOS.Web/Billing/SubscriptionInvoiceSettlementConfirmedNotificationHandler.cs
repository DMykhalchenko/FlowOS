// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Billing;

/// <summary>
/// #5985/DEC-140 — a human attested that a bank-transfer invoice's money arrived (ADR-0020). DEC-140's
/// reason column for this action is "the reference" — the same Reference the operator typed at issuing
/// time, re-read off the invoice here rather than carried on the event (mirrors
/// <see cref="SubscriptionChargeFailedNotificationHandler"/>'s own re-read of NextChargeAt).
/// </summary>
public sealed class SubscriptionInvoiceSettlementConfirmedNotificationHandler : SubscriptionSubjectNotificationHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly ILogger<SubscriptionInvoiceSettlementConfirmedNotificationHandler> _logger;

    public SubscriptionInvoiceSettlementConfirmedNotificationHandler(
        ISubscriptionRepository subscriptions,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        ILogger<SubscriptionInvoiceSettlementConfirmedNotificationHandler> logger)
        : base(hostResolver, requestNotification, logger)
    {
        _subscriptions = subscriptions;
        _logger = logger;
    }

    public override string EventType =>
        typeof(FlowOS.Modules.Platform.Domain.Subscriptions.SubscriptionInvoiceSettlementConfirmed).FullName!;

    protected override string TemplateKey => SubscriptionNotificationTemplateKeys.InvoiceSettlementConfirmed;

    public override async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<InvoiceSettlementConfirmedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.subscription_invoice_settlement_confirmed_unreadable");

        var subject = new SubscriptionSubject(payload.Subject.Kind, payload.Subject.Id);

        var subscription = await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false);
        var invoice = subscription?.Invoices.FirstOrDefault(i => i.Id.Value == payload.InvoiceId.Value);
        if (invoice is null)
        {
            _logger.LogWarning(
                "SubscriptionInvoiceSettlementConfirmed for invoice {InvoiceId} but no matching invoice exists. Not retried.",
                payload.InvoiceId.Value);
            return;
        }

        var parameters = new Dictionary<string, string> { ["Reference"] = invoice.Reference };

        await NotifySubjectAsync(subject, payload.SubscriptionId.Value, payload.ConfirmedAt, parameters, cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record InvoiceSettlementConfirmedPayload(
        GuidValue SubscriptionId, SubjectPayload Subject, InvoiceIdValue InvoiceId, string ConfirmedBy, DateTimeOffset ConfirmedAt);

    private sealed record SubjectPayload(SubscriptionSubjectKind Kind, Guid Id);

    private sealed record GuidValue(Guid Value);

    private sealed record InvoiceIdValue(Guid Value);
}
