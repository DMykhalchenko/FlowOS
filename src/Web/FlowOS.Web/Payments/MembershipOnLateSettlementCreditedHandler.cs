// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// D52-X17a (#11261, layer 3) — the host kept a late payment for a membership purchase («Зарахувати»): the money landed, so the client gets the membership, as for any settlement
/// (<see cref="MembershipGrantOnSettlementHandler"/> for the whole rule). The purchase was reopened by the same orchestration BEFORE the credit (HostPaymentClient.CreditLateSettlementAsync), because the
/// lapse had cancelled it; a purchase that is still cancelled is left alone by the base, as ever. The window starts the day the host kept the payment (the event's own instant), never in the past.
/// </summary>
public sealed class MembershipOnLateSettlementCreditedHandler : MembershipGrantOnSettlementHandler
{
    public MembershipOnLateSettlementCreditedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger<MembershipOnLateSettlementCreditedHandler> logger)
        : base(purchases, memberships, gifts, studioTime, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.LateSettlementCredited).FullName!;
}
