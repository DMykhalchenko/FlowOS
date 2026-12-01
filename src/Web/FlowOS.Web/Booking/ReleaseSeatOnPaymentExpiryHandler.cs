// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

/// <summary>
/// #3639 — the client's online checkout lapsed without being paid. The seat goes back to the class; see
/// <see cref="SeatReleaseOnPaymentAbandonmentHandler"/> for the whole rule.
/// </summary>
public sealed class ReleaseSeatOnPaymentExpiryHandler : SeatReleaseOnPaymentAbandonmentHandler
{
    public ReleaseSeatOnPaymentExpiryHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPractitionerPaymentPolicyQueryHandler practitionerPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<ReleaseSeatOnPaymentExpiryHandler> logger)
        : base(timingPolicy, practitionerPolicy, bookings, slots, cancel, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentExpired).FullName!;

    protected override string ReasonCode => "payment_expired";
}
