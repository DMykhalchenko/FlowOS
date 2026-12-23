// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>#10568 — a Monobank payment completed. See the base class for the fan-out decision.</summary>
public sealed class MonobankPaymentCompletedPayerNotificationHandler : PaymentPayerNotificationHandler
{
    public MonobankPaymentCompletedPayerNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        RequestNotificationHandler requestNotification,
        IReleaseFlagGate flags,
        ILogger<MonobankPaymentCompletedPayerNotificationHandler> logger)
        : base(payments, orders, requestNotification, flags, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
