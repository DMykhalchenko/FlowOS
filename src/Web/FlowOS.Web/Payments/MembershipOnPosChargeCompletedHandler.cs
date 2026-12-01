// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3820 — an in-person POS («Термінал») charge confirmed by the bank against a membership purchase. The
/// grant hangs on the CONFIRMATION (#2872), never on the charge being initiated: a token in flight is not
/// money received. See <see cref="MembershipGrantOnSettlementHandler"/> for the whole rule.
/// </summary>
public sealed class MembershipOnPosChargeCompletedHandler : MembershipGrantOnSettlementHandler
{
    public MembershipOnPosChargeCompletedHandler(
        IMembershipPurchaseRepository purchases,
        IMembershipRepository memberships,
        IMembershipGiftRepository gifts,
        StudioTime studioTime,
        ILogger<MembershipOnPosChargeCompletedHandler> logger)
        : base(purchases, memberships, gifts, studioTime, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted).FullName!;
}
