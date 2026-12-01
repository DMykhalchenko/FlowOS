// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3820 — a staff member recorded the money for a membership purchase: cash at the desk
/// (<c>RecordOfflinePaymentCommand</c>) or a comp (<c>RecordCompCommand</c>), both of which settle through
/// <c>Payment.Accept</c>. A comp grants the membership as well, deliberately — see
/// <see cref="MembershipGrantOnSettlementHandler"/> for that ruling and the whole rule.
/// </summary>
public sealed class MembershipOnPaymentAcceptedHandler : MembershipGrantOnSettlementHandler
{
    public MembershipOnPaymentAcceptedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger<MembershipOnPaymentAcceptedHandler> logger)
        : base(purchases, memberships, gifts, studioTime, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAccepted).FullName!;
}
