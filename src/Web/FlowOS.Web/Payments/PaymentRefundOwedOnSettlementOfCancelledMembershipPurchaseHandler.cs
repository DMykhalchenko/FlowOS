// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #8657 (AUD-MEMB-006) — money that lands on a membership purchase which is already <c>Cancelled</c>, while its
/// order still stands, is owed back. Owner ruling 2026-10-27: route it to <c>RefundOwed</c>.
///
/// <para><b>The half #3821 cannot see.</b> <see cref="PaymentRefundOwedOnSettlementOfVoidedOrderHandler"/> asks
/// "is the order this money settled voided?". A purchase can be cancelled with its order left standing — the order
/// repointed to another subject (<c>VoidOrderAsync</c> returns early), or the void refused because money was
/// already on it — and a settlement that arrives afterwards passes that handler's question unflagged. The grant
/// handler (<see cref="MembershipGrantOnSettlementHandler"/>) then refuses to grant and, until this existed, left
/// a warning log as the only trace: the client had paid for nothing and no record said so.</para>
///
/// <para>A separate family rather than a branch in either neighbour: the grant handler is about what the client
/// GETS and must stay free of Payments' repositories; the voided-order handler is about the order and knows
/// nothing of purchases. This one is the only place that reads both.</para>
/// </summary>
/// <remarks>
/// <para><b>Reason code.</b> <see cref="RefundOwedReason.SettledAfterPurchaseCancelled"/>, its own value: the host reads
/// the reason next to a live order, and «order voided after payment» (<see cref="RefundOwedReason.SettledAfterOrderVoided"/>)
/// would be false there.</para>
///
/// <para><b>An order that IS voided is left to #3821's handler</b>, so one settlement is never marked by two
/// writers with two spellings of the same obligation. <b>An order that now stands for ANOTHER subject is left
/// alone too</b> (the same early return as <c>MembershipPurchaseCancellationHandler.VoidOrderAsync</c>): money on
/// it pays what the order covers now, so nothing is owed back.</para>
///
/// <para>Nothing here refunds money at the provider; like every <c>RefundOwed</c> it records the obligation and
/// raises <c>PaymentRefundOwed</c>, which the host-alert handler turns into a notification.</para>
/// </remarks>
public abstract class PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandler : IOutboxEventHandler
{
    private readonly IMembershipPurchaseRepository _purchases;
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ILogger _logger;

    protected PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandler(
        IMembershipPurchaseRepository purchases,
        IPaymentRepository payments,
        IOrderRepository orders,
        ILogger logger)
    {
        _purchases = purchases;
        _payments = payments;
        _orders = orders;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.settlement_unreadable");

        // Every consumer sees every payment; a booking payment or a shop order is "not mine", not an error.
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payload.OrderId, out var purchaseId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);

        var purchase = await _purchases
            .FindAsync(new MembershipPurchaseId(purchaseId), tenantId, cancellationToken)
            .ConfigureAwait(false);

        // Only a purchase that is ALREADY cancelled. One still Requested is the grant handler's; one that is
        // cancelled later is swept by MembershipPurchaseCancellationHandler, which marks the settled rows itself.
        if (purchase is null || purchase.Status != MembershipPurchaseStatus.Cancelled)
            return;

        var payment = await _payments
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (payment is null)
            return;

        // Only a row that MOVED MONEY can be owed back; a Comp or WriteOff settles with nothing changing hands.
        if (payment.Kind is not (SettlementKind.Charge or SettlementKind.Cash))
            return;

        // The CURRENT status, not the event's: a replay can find the row already moved on, and MarkRefundOwed
        // throws on any non-settled status, which would jam this outbox row's retries.
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            return;

        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);

        // No order, a voided one (#3821's), or one repointed at another subject: not this handler's to flag.
        if (order is null || order.IsVoided || order.CurrentSubjectRef != MembershipPurchaseOrderId.For(purchaseId))
            return;

        // The SETTLEMENT's own instant, not the drain's: RefundOwedAt is what the money views read.
        payment.MarkRefundOwed(RefundOwedReason.SettledAfterPurchaseCancelled, payload.OccurredAt);

        // Payment carries an xmin concurrency token (#5064); a lost race is logged and skipped, and the outbox's
        // at-least-once redelivery is this handler's own retry.
        if (!await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "Payment {PaymentId} was settled by another writer while marking it RefundOwed after cancelled membership purchase {PurchaseId}; left as that writer settled it.",
                payment.Id.Value, purchaseId);
            return;
        }

        _logger.LogWarning(
            "{EventType} arrived for membership purchase {PurchaseId}, already cancelled ({Reason}) — no membership granted; payment {PaymentId} recorded as refund-owed.",
            EventType, purchaseId, purchase.CancellationReason, payment.Id.Value);
    }

    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
