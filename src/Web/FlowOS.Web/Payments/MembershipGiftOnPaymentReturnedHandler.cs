// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// D52-X39 (#11551), owner 2026-11-27 — a gift is <c>Refunded</c> when its money is actually BACK with the payer, and from then it cannot be activated; while the money is only owed, the gift stands as it
/// is. Judged by the ledger of the gift's order, not by the one row of the event: a part returned leaves the charge owed, and a duplicate payment handed back leaves the one that paid — neither changes the
/// gift. A gift already activated is left alone: the membership is not taken back by a return of money.
/// </summary>
public abstract class MembershipGiftOnPaymentReturnedHandler : IOutboxEventHandler
{
    private readonly IMembershipGiftRepository _gifts;
    private readonly IPaymentRepository _payments;
    private readonly ILogger _logger;

    protected MembershipGiftOnPaymentReturnedHandler(IMembershipGiftRepository gifts, IPaymentRepository payments, ILogger logger)
    {
        _gifts = gifts;
        _payments = payments;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ReturnedPayload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        // Every consumer sees every payment; one that is not a membership purchase is "not mine", not an error.
        if (!MembershipPurchaseOrderId.TryParsePurchaseId(payload.OrderId, out var purchaseId))
            return;

        var tenantId = new TenantId(payload.TenantId.Value);
        var gift = await _gifts.FindByPurchaseAsync(tenantId, purchaseId, cancellationToken).ConfigureAwait(false);
        if (gift is null || gift.State == GiftState.Refunded)
            return;

        if (gift.State == GiftState.Activated)
        {
            _logger.LogInformation("Money of membership gift {GiftId} went back after it was activated: the membership stays.", gift.Id.Value);
            return;
        }

        var payment = await _payments.FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (payment is null)
            return;

        var rows = await _payments.GetByOrderAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (rows.Any(p => p.Kind is SettlementKind.Charge or SettlementKind.Cash && p.Status is PaymentStatus.Completed or PaymentStatus.Accepted or PaymentStatus.RefundOwed))
            return;

        gift.Refund(payload.OccurredAt);

        // Lost to an activation or the expiry sweep: throw so the message is delivered again and judged against what the gift is then.
        if (!await _gifts.TrySaveConcurrentlyAsync(gift, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
    }

    // The two returning events share this prefix; each adds members of its own that System.Text.Json ignores here. Value objects serialise as { "Value": "<guid>" }.
    private sealed record ReturnedPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}

/// <summary>The provider returned the money, or reported that it had been reversed.</summary>
public sealed class MembershipGiftOnPaymentRefundedHandler(IMembershipGiftRepository gifts, IPaymentRepository payments, ILogger<MembershipGiftOnPaymentRefundedHandler> logger)
    : MembershipGiftOnPaymentReturnedHandler(gifts, payments, logger)
{
    public override string EventType => typeof(PaymentRefunded).FullName!;
}

/// <summary>The host attested a return made outside FlowOS.</summary>
public sealed class MembershipGiftOnPaymentRefundedManuallyHandler(IMembershipGiftRepository gifts, IPaymentRepository payments, ILogger<MembershipGiftOnPaymentRefundedManuallyHandler> logger)
    : MembershipGiftOnPaymentReturnedHandler(gifts, payments, logger)
{
    public override string EventType => typeof(PaymentRefundedManually).FullName!;
}
