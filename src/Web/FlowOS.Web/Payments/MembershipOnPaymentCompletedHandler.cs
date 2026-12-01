// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3737 — a LiqPay card settlement against a membership purchase. See
/// <see cref="MembershipGrantOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipOnPaymentCompletedHandler : MembershipGrantOnSettlementHandler
{
    public MembershipOnPaymentCompletedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger<MembershipOnPaymentCompletedHandler> logger)
        : base(purchases, memberships, gifts, studioTime, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentCompleted).FullName!;
}
