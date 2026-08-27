// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#3821 — a POS charge completing after its order was voided.</summary>
public sealed class PosChargeCompletedOnVoidedOrderHandler : PaymentRefundOwedOnSettlementOfVoidedOrderHandler
{
    public PosChargeCompletedOnVoidedOrderHandler(
        IPaymentRepository payments, IOrderRepository orders, ILogger<PosChargeCompletedOnVoidedOrderHandler> logger)
        : base(payments, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted).FullName!;
}
