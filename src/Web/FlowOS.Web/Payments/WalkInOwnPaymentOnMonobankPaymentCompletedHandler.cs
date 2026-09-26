// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// DEC-148 rule 2 — the monobank settlement. See <see cref="WalkInOwnPaymentOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class WalkInOwnPaymentOnMonobankPaymentCompletedHandler : WalkInOwnPaymentOnSettlementHandler
{
    public WalkInOwnPaymentOnMonobankPaymentCompletedHandler(
        IActOccurrenceRepository occurrences,
        IOrderRepository orders,
        ILogger<WalkInOwnPaymentOnMonobankPaymentCompletedHandler> logger)
        : base(occurrences, orders, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
