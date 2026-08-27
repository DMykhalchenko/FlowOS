// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3830 — the in-person POS charge for a membership purchase came back refused. The attempt is abandoned
/// and its order voided; see <see cref="MembershipPurchaseCancellationHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipPurchaseOnPosChargeFailedHandler : MembershipPurchaseCancellationHandler
{
    public MembershipPurchaseOnPosChargeFailedHandler(
        IMembershipPurchaseRepository purchases,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<MembershipPurchaseOnPosChargeFailedHandler> logger)
        : base(purchases, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeFailed).FullName!;

    protected override string ReasonCode => "membership_purchase.payment_failed";
}
