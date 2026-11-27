// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3820 — a Monobank invoice settled against a membership purchase. See
/// <see cref="MembershipGrantOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipOnMonobankPaymentCompletedHandler : MembershipGrantOnSettlementHandler
{
    public MembershipOnMonobankPaymentCompletedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger<MembershipOnMonobankPaymentCompletedHandler> logger)
        : base(purchases, memberships, gifts, studioTime, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
