// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>#9826 — a <c>PaymentAccepted</c> settled against a membership extension. See <see cref="MembershipExtensionPaidOnSettlementHandler"/> for the whole rule.</summary>
public sealed class MembershipExtensionPaidOnAcceptedHandler : MembershipExtensionPaidOnSettlementHandler
{
    public MembershipExtensionPaidOnAcceptedHandler(
        RecordMembershipExtensionPaymentHandler record, IPaymentRepository payments, ILogger<MembershipExtensionPaidOnAcceptedHandler> logger)
        : base(record, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAccepted).FullName!;
}
