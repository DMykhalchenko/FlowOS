// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// DEC-148 rule 2 — the LiqPay settlement. See <see cref="WalkInOwnPaymentOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class WalkInOwnPaymentOnPaymentCompletedHandler : WalkInOwnPaymentOnSettlementHandler
{
    public WalkInOwnPaymentOnPaymentCompletedHandler(
        IActOccurrenceRepository occurrences,
        IOrderRepository orders,
        ILogger<WalkInOwnPaymentOnPaymentCompletedHandler> logger)
        : base(occurrences, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!;
}
