// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3988 — the client's tap never reached a payment at all, so the purchase it opened is abandoned and the
/// debt taken off the books, exactly as if the payment had failed.
/// </summary>
/// <remarks>
/// <para><b>The case its four siblings cannot see.</b> Every other cancellation trigger is a transition on
/// a <c>Payment</c> row — failed, expired, declined by Monobank, refused at the POS. This one has no row to
/// transition: <c>GenerateLiqPayCheckoutCommand</c> refuses a studio with no usable connection BEFORE the
/// payment is created, so the purchase stays <c>Requested</c> and its order stays live with nothing that
/// will ever act on either. Measured live on 2026-08-12 against a studio with no LiqPay connection: two
/// taps, two <c>Requested</c> purchases, two live orders, <b>zero</b> payment rows, and every outbox
/// message handled without error. Nothing was broken; nothing was watching.</para>
///
/// <para>The reason code says <i>never started</i> rather than reusing <c>payment_failed</c>, because to
/// whoever reads it later those are different facts about the studio: a failed charge is a client's card,
/// an order that was never attempted is usually the studio's own payment configuration.</para>
/// </remarks>
public sealed class MembershipPurchaseOnOrderUnattemptedHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnOrderUnattemptedHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnOrderUnattemptedHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt).FullName!;

    protected override string ReasonCode => "membership_purchase.checkout_never_started";

    /// <summary>
    /// The envelope differs from a payment outcome's and the base cannot read it: there is no
    /// <c>PaymentId</c> to name, and the subject reference arrives under <c>SubjectRef</c> rather than as a
    /// provider-facing <c>OrderId</c> — a ref this order never had, because no provider was ever called.
    /// </summary>
    /// <remarks>
    /// The event also carries an <c>OrderId</c>, and it is deliberately NOT what is parsed here: that field
    /// is the Payments-side aggregate id, whereas what identifies a membership purchase is the subject the
    /// order stands for. Reading it would parse false on every event and this handler would silently do
    /// nothing — the failure that looks exactly like working correctly.
    /// </remarks>
    protected override bool TryReadPurchase(string payload, out TenantId tenantId, out Guid purchaseId)
    {
        var unattempted = JsonSerializer.Deserialize<OrderUnattemptedPayload>(payload)
            ?? throw new InvalidOperationException("outbox.order_unattempted_unreadable");

        tenantId = new TenantId(unattempted.TenantId.Value);

        // Every order in the platform reaches this handler, so "not a membership purchase" — a booking's
        // held seat, a shop order — is the ordinary answer, not an error. A booking's unattempted order is
        // left standing on purpose: book-then-pay means the seat is real and the studio can still settle it
        // at the desk, which is the whole reason the sweep announces instead of voiding.
        return MembershipPurchaseOrderId.TryParsePurchaseId(unattempted.SubjectRef, out purchaseId);
    }

    /// <summary>
    /// The premise of THIS trigger is an absence — "no settlement row was ever created against this order" —
    /// and an absence measured by the sweep's SELECT can stop being true before the outbox row drains.
    /// </summary>
    /// <remarks>
    /// Any row at all disqualifies it, which is stricter than the base's void guard and deliberately so:
    /// that guard refuses only on <c>Completed</c>/<c>Accepted</c>, because for a payment OUTCOME trigger a
    /// Pending row is not evidence of anything. Here it is the whole story. The sequence is ordinary, not
    /// exotic: an order sits 24h+ after a refused checkout, the client returns and taps Pay, the checkout
    /// creates a Pending payment, and this announcement drains a moment later — the first tick after a
    /// deploy is exactly when the outbox has a backlog to work through. Without this the purchase is
    /// cancelled and its order voided WHILE THE CLIENT IS ON THE PROVIDER'S PAGE, and when they pay,
    /// MembershipGrantOnSettlementHandler takes its cancelled branch and logs that the client has paid for
    /// nothing with no refund recorded. Cancelling is safe only while nothing has been attempted.
    /// </remarks>
    protected override async Task<bool> StillAppliesAsync(
        TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
    {
        var order = await Orders
            .FindBySubjectRefAsync(tenantId, MembershipPurchaseOrderId.For(purchaseId), cancellationToken)
            .ConfigureAwait(false);

        // No order at all: nothing has been attempted against it by definition, and the purchase is exactly
        // the stranded row this handler exists for.
        if (order is null)
            return true;

        var settlements = await Payments
            .GetByOrderAsync(order.Id, tenantId, cancellationToken)
            .ConfigureAwait(false);

        return settlements.Count == 0;
    }

    private sealed record OrderUnattemptedPayload(
        GuidValue TenantId, string SubjectRef, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
