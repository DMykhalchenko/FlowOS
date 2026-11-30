// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

/// <summary>
/// #3832 / owner ruling on #3845 — the card holding this seat was REFUSED, and the grace window the client
/// had to find another one has run out. The seat goes back to the class; see
/// <see cref="SeatReleaseOnPaymentAbandonmentHandler"/> for the whole rule.
/// </summary>
/// <remarks>
/// This subscribes the LAPSE, never the refusal itself (<c>PaymentFailed</c>,
/// <c>MonobankPaymentFailed</c>, <c>PosChargeFailed</c>) — that is the ruling, and it is also what keeps the
/// retry path alive: cancelling on the refusal voids the order, and a voided order reads as settled, so the
/// second card the client is already reaching for would be refused with
/// <c>payment.order_already_settled</c>.
/// </remarks>
public sealed class ReleaseSeatOnAbandonmentLapseHandler : SeatReleaseOnPaymentAbandonmentHandler
{
    public ReleaseSeatOnAbandonmentLapseHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPractitionerPaymentPolicyQueryHandler practitionerPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<ReleaseSeatOnAbandonmentLapseHandler> logger)
        : base(timingPolicy, practitionerPolicy, bookings, slots, cancel, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.PaymentAbandonmentLapsed).FullName!;

    protected override string ReasonCode => "payment_failed";
}
