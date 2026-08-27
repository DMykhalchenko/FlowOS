// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3830 — Monobank refused the payment for a membership purchase. The attempt is abandoned and its order
/// voided; see <see cref="MembershipPurchaseCancellationHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipPurchaseOnMonobankPaymentFailedHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnMonobankPaymentFailedHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnMonobankPaymentFailedHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentFailed).FullName!;

    // The same reason as the LiqPay refusal, deliberately: the reason records what happened to the
    // PURCHASE, and "the payment was refused" is the same fact whichever provider refused it. The event
    // type is already in the log line for the provider question.
    protected override string ReasonCode => "membership_purchase.payment_failed";
}
