// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>#10568 — a Monobank payment completed. See the base class for the fan-out decision.</summary>
internal sealed class MonobankPaymentCompletedPayerNotificationHandler : PaymentPayerNotificationHandler
{
    public MonobankPaymentCompletedPayerNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        RequestNotificationHandler requestNotification,
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        ClassWhereLine where,
        StudioTime studioTime,
        IReleaseFlagGate flags,
        ILogger<MonobankPaymentCompletedPayerNotificationHandler> logger)
        : base(payments, orders, requestNotification, bookings, slots, where, studioTime, flags, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.MonobankPaymentCompleted).FullName!;
}
