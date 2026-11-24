// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>#3872 — an in-person terminal charge confirmed at the bank. See the base class for the fan-out decision.</summary>
public sealed class PosChargeCompletedHostNotificationHandler : PaymentHostNotificationHandler
{
    public PosChargeCompletedHostNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        HostPushRequester push,
        ILogger<PosChargeCompletedHostNotificationHandler> logger)
        : base(payments, orders, hostResolver, reachability, requestNotification, clients, bookings, slots, push, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PosChargeCompleted).FullName!;
}
