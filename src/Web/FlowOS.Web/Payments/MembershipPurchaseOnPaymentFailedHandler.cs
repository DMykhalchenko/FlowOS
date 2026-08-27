// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3738 — the provider refused the payment for a membership purchase. The attempt is abandoned and its
/// order voided; see <see cref="MembershipPurchaseCancellationHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipPurchaseOnPaymentFailedHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnPaymentFailedHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnPaymentFailedHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentFailed).FullName!;

    protected override string ReasonCode => "membership_purchase.payment_failed";
}
