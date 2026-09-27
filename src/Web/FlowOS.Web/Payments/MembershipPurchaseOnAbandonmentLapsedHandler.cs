// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #6426 — a declined in-person or online charge on a membership purchase now starts a grace window
/// instead of cancelling on the spot: this subscribes the LAPSE (<c>PaymentAbandonmentLapsed</c>), never
/// the refusal itself (<c>PaymentFailed</c>, <c>MonobankPaymentFailed</c>, <c>PosChargeFailed</c>) — the
/// desk gets the same room to retry a wrong PIN that Booking's <c>ReleaseSeatOnAbandonmentLapseHandler</c>
/// gives a declined card. Cancelling on the refusal itself would void the order, and a voided order reads
/// as settled — the very retry this exists to allow would be refused with
/// <c>payment.order_already_settled</c>.
/// </summary>
/// <remarks>
/// Replaces <c>MembershipPurchaseOnPosChargeFailedHandler</c> (#3830), <c>MembershipPurchaseOnPaymentFailedHandler</c>
/// and <c>MembershipPurchaseOnMonobankPaymentFailedHandler</c> (both #3738) — all three subscribed a refusal
/// event directly and cancelled immediately, which is exactly the defect #6426 (owner ruling on #6359,
/// «Должен быть повтор») removes. The grace window reused here is
/// <c>PaymentExpiryWorker.FailureGrace</c> — the platform's one answer to "how long does a client get to
/// retry a declined card," already generic over every <c>Payment</c> row regardless of which module it
/// belongs to. <c>MembershipPurchaseOnPaymentExpiredHandler</c> and
/// <c>MembershipPurchaseOnOrderUnattemptedHandler</c> are untouched: both already name a window that ran
/// out, not a refusal that just happened.
/// </remarks>
public sealed class MembershipPurchaseOnAbandonmentLapsedHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnAbandonmentLapsedHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnAbandonmentLapsedHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed).FullName!;

    protected override string ReasonCode => "membership_purchase.payment_failed";

    protected override bool GuardsAgainstLiveSiblingOrSettledOrder => true;
}
