// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#3821 — a card payment settling after its order was voided. See the base class for the rule.</summary>
public sealed class PaymentCompletedOnVoidedOrderHandler : PaymentRefundOwedOnSettlementOfVoidedOrderHandler
{
    public PaymentCompletedOnVoidedOrderHandler(
        IPaymentRepository payments, IOrderRepository orders, ILogger<PaymentCompletedOnVoidedOrderHandler> logger)
        : base(payments, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!;
}
