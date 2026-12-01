// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>#5886 — a settlement was recorded owed back (booking cancellation, order void). See the base class.</summary>
public sealed class PaymentRefundOwedNotificationHandler : PaymentRefundOwedHostAlertHandler
{
    public PaymentRefundOwedNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        HostPushRequester push,
        ILogger<PaymentRefundOwedNotificationHandler> logger)
        : base(payments, orders, hostResolver, reachability, requestNotification, clients, push, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentRefundOwed).FullName!;
}
