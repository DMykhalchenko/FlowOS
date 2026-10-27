// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#8657 — a Monobank payment settling against an already cancelled membership purchase. See the base class for the rule.</summary>
public sealed class MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler : PaymentRefundOwedOnSettlementOfCancelledMembershipPurchaseHandler
{
    public MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler(
        IMembershipPurchaseRepository purchases, IPaymentRepository payments, IOrderRepository orders, ILogger<MonobankPaymentCompletedOnCancelledMembershipPurchaseHandler> logger)
        : base(purchases, payments, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
