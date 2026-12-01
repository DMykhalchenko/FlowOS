// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

using FlowOS.Web.Notifications;

namespace FlowOS.Web.Payments;

/// <summary>#3782 — cash (or a comp/write-off) recorded by hand. See the base class for the fan-out decision.</summary>
public sealed class OverSettledOrderOnPaymentAcceptedHandler : OverSettledOrderHostAlertHandler
{
    public OverSettledOrderOnPaymentAcceptedHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        OverSettledOrderActionItemWriter actionItems,
        HostPushRequester push,
        ILogger<OverSettledOrderOnPaymentAcceptedHandler> logger)
        : base(payments, orders, hostResolver, requestNotification, clients, actionItems, push, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAccepted).FullName!;
}
