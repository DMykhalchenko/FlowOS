// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#3821 — cash or a comp recorded against an order that was already voided.</summary>
public sealed class PaymentAcceptedOnVoidedOrderHandler : PaymentRefundOwedOnSettlementOfVoidedOrderHandler
{
    public PaymentAcceptedOnVoidedOrderHandler(
        IPaymentRepository payments, IOrderRepository orders, ILogger<PaymentAcceptedOnVoidedOrderHandler> logger)
        : base(payments, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAccepted).FullName!;
}
