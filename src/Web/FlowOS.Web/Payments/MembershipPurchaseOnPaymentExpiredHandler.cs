// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3738 — the payment window for a membership purchase ran out. The attempt is abandoned and its order
/// voided; see <see cref="MembershipPurchaseCancellationHandler"/> for the whole rule.
/// </summary>
/// <remarks>
/// The second consumer of <c>PaymentExpired</c>, alongside <c>ReleaseSeatOnPaymentExpiryHandler</c>. The
/// two never collide: each parses the event's order ref through its own convention, and a ref produced by
/// one returns false for the other.
/// </remarks>
public sealed class MembershipPurchaseOnPaymentExpiredHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnPaymentExpiredHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnPaymentExpiredHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentExpired).FullName!;

    protected override string ReasonCode => "membership_purchase.payment_expired";

    protected override bool DefersToLivePendingSibling => true;
}
