// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#3821 — a Monobank invoice settling after its order was voided.</summary>
public sealed class MonobankPaymentCompletedOnVoidedOrderHandler : PaymentRefundOwedOnSettlementOfVoidedOrderHandler
{
    public MonobankPaymentCompletedOnVoidedOrderHandler(
        IPaymentRepository payments, IOrderRepository orders, ILogger<MonobankPaymentCompletedOnVoidedOrderHandler> logger)
        : base(payments, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
