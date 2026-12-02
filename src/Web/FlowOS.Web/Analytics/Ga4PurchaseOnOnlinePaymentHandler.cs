// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 (layer 2) — a completed ONLINE payment (LiqPay, monobank; owner ruling 02.12: not a terminal, a staff-recorded or a late
/// settlement) counted as a GA4 <c>purchase</c> from the server, for a checkout whose payer granted analytics consent: only an attempt
/// that kept a <see cref="ConversionVisitor"/> is sent. <c>transaction_id</c> is the ORDER (owner ruling), so a second attempt or a
/// repeated delivery of the same order is one purchase — GA4 drops a repeated transaction_id. Best effort: never throws.
/// </summary>
internal abstract class Ga4PurchaseOnOnlinePaymentHandler(
    IPaymentRepository payments, IOrderRepository orders, Ga4ConversionSender sender, ILogger logger) : IOutboxEventHandler
{
    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload);
        if (payload is null)
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var payment = await payments.FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (payment is not { Kind: SettlementKind.Charge, ConversionVisitor: { } visitor })
            return;

        var order = await orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            logger.LogInformation("{EventType}: no purchase sent for payment {PaymentId}, its order was not found", EventType, payment.Id.Value);
            return;
        }

        var parameters = new Dictionary<string, object>
        {
            ["transaction_id"] = order.Id.Value.ToString(),
            ["value"] = decimal.Round(payment.AmountKopecks / 100m, 2),
            ["currency"] = "UAH",
        };
        await sender.SendAsync(new Ga4Conversion(new Ga4Visitor(visitor.ClientId, visitor.SessionId, visitor.AdConsent), "purchase", parameters), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
