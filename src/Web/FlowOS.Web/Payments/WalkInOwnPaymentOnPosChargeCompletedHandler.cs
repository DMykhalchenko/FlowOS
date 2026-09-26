// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// DEC-148 rule 2 — the in-person terminal charge, bank-confirmed. See <see cref="WalkInOwnPaymentOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class WalkInOwnPaymentOnPosChargeCompletedHandler : WalkInOwnPaymentOnSettlementHandler
{
    public WalkInOwnPaymentOnPosChargeCompletedHandler(
        IActOccurrenceRepository occurrences,
        IOrderRepository orders,
        ILogger<WalkInOwnPaymentOnPosChargeCompletedHandler> logger)
        : base(occurrences, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted).FullName!;
}
