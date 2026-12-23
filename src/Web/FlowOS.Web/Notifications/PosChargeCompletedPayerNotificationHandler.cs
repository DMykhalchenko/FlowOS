// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>#10568 — an in-person terminal charge completed. See the base class for the fan-out decision.</summary>
public sealed class PosChargeCompletedPayerNotificationHandler : PaymentPayerNotificationHandler
{
    public PosChargeCompletedPayerNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        RequestNotificationHandler requestNotification,
        IReleaseFlagGate flags,
        ILogger<PosChargeCompletedPayerNotificationHandler> logger)
        : base(payments, orders, requestNotification, flags, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted).FullName!;
}
