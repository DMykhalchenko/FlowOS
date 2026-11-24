// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

using FlowOS.Web.Notifications;

namespace FlowOS.Web.Payments;

/// <summary>#3782 — a Monobank invoice settled. See the base class for the fan-out decision.</summary>
public sealed class OverSettledOrderOnMonobankPaymentCompletedHandler : OverSettledOrderHostAlertHandler
{
    public OverSettledOrderOnMonobankPaymentCompletedHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        OverSettledOrderActionItemWriter actionItems,
        HostPushRequester push,
        ILogger<OverSettledOrderOnMonobankPaymentCompletedHandler> logger)
        : base(payments, orders, hostResolver, requestNotification, clients, actionItems, push, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
