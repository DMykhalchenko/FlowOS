// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// D52-X39d (#11551), owner 2026-11-27 — an unactivated gift that passed its date is an advance owed back to the payer, and the system records it: nobody has to remember to start the return. The money
/// settled on the gift's purchase becomes <c>RefundOwed</c>, and from there it is an ordinary debt of the space: its host is told, «Потребує дії» carries it, and «Повернути» pays it back. The space is
/// told nothing separate about the expiry itself.
/// </summary>
/// <remarks>Only money that moved is owed: a settled Charge or Cash row. A Comp or WriteOff took nothing from anyone. Nothing here calls the provider.</remarks>
public sealed class PaymentRefundOwedOnMembershipGiftExpiredHandler(
    IMembershipGiftRepository gifts,
    IOrderRepository orders,
    IPaymentRepository payments,
    ILogger<PaymentRefundOwedOnMembershipGiftExpiredHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(MembershipGiftExpired).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var expired = JsonSerializer.Deserialize<MembershipGiftExpired>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        // The CURRENT state, not the event's: a gift whose money has already gone back is Refunded and owes nothing.
        var gift = await gifts.FindAsync(expired.TenantId, expired.GiftId, cancellationToken).ConfigureAwait(false);
        if (gift is not { State: GiftState.Expired })
            return;

        var subjectRef = MembershipPurchaseOrderId.For(gift.PurchaseId);
        var order = await orders.FindBySubjectRefAsync(gift.TenantId, subjectRef, cancellationToken).ConfigureAwait(false);
        if (order is null || order.CurrentSubjectRef != subjectRef)
        {
            // A gift is issued only by money settled on its purchase's order, so this is money nobody can find: loud, and not retried.
            logger.LogError("Membership gift {GiftId} expired unactivated, but no order stands for its purchase {PurchaseId}: the debt to the buyer is not recorded.", gift.Id.Value, gift.PurchaseId);
            return;
        }

        var rows = await payments.GetByOrderAsync(order.Id, gift.TenantId, cancellationToken).ConfigureAwait(false);
        foreach (var payment in rows.Where(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted && !RefundLedger.IsFullyRefunded(p, rows)))
        {
            if (await RefundOwedWriter.MarkAsync(payments, payment, RefundOwedReason.GiftNotActivated, expired.OccurredAt, logger, cancellationToken).ConfigureAwait(false) is not null)
                logger.LogInformation("Membership gift {GiftId} expired unactivated: payment {PaymentId} recorded as refund-owed.", gift.Id.Value, payment.Id.Value);
        }
    }
}
