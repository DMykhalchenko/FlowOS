// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Booking;

/// <summary>
/// #5566 — the seat was never paid for because the checkout never happened at all. The seat goes back to
/// the class on the same tenant-policy terms as its two siblings; see
/// <see cref="SeatReleaseOnPaymentAbandonmentHandler"/> for the whole rule.
/// </summary>
/// <remarks>
/// <para><b>The case the other two cannot see, and the reason it survived them.</b> Both existing routes
/// are events raised BY A PAYMENT ROW — <c>PaymentExpired</c> from the TTL sweep, <c>PaymentAbandonmentLapsed</c>
/// from the grace sweep — and both sweeps are predicates over <c>payments.payments</c>. A booking whose
/// checkout never started has no row for either predicate to be true of: <c>ConfirmAsync</c> reserves the
/// seat FIRST (book-then-pay) and only then generates a checkout, so every path that ends before the
/// checkout — the student choosing to pay at the studio, a provider refusing the request, the
/// <c>catch (InvalidOperationException)</c> branch that deliberately leaves the booking standing — confirms
/// a seat and creates an order with <b>zero</b> payment rows behind it. Nothing then re-examines that
/// booking, ever. Measured on production 2026-09-10: a confirmed seat, an order owing 300,00 ₴, and no
/// payment row anywhere in the database.</para>
///
/// <para><b>What fires instead:</b> <c>LapseUnattemptedOrdersCommand</c> (#3988), the one sweep in Payments
/// that starts from the ORDER and anti-joins against payments, so an absence is exactly what it can see.
/// It announced booking orders once and was scoped away from them by #3991 — correctly at the time, because
/// no booking subscriber existed and every announcement became an outbox row claimed by nobody. This handler
/// is that subscriber, so <c>BookingPaymentOrderId.Prefix</c> goes back into the sweep's scope alongside it
/// (both halves in one change, which <c>UnattemptedSweepScopeCoversEverySubscriberTests</c> enforces).</para>
///
/// <para><b>Owner ruling 2026-09-10 — it releases EVERY such seat, not only a self-service one.</b> A
/// booking with no payment row is not only the abandoned-checkout case: a host adding participants on class
/// creation and marking one <c>Unsettled</c> writes no payment row BY DESIGN (<c>CreateSlotPage</c> — "the
/// only choice that asserts nothing"), and neither <c>TelegramBookingAdapter.BookAsync</c> nor
/// <c>POST /bookings</c> generates a checkout either. On a <c>Required</c> studio all of them are released
/// here, 24h after confirmation. Asked because it is destructive and the alternatives were real — release
/// only what the public page booked (needs a durable prepay-expected fact on <c>Booking</c>, which does not
/// exist), or notify the host and hold the seat. The ruling is the literal reading: Required means required,
/// and a seat nobody paid for goes back whoever opened it. Neither older route could reach these bookings,
/// because both needed a payment row to exist — so this is new behaviour for those paths, not a
/// continuation.</para>
///
/// <para><b>And a policy change governs new bookings, not old seats</b> (same ruling). <c>AttemptLapsedAt</c>
/// is stamped by the SWEEP, before the timing policy is read at drain time, so every booking order is marked
/// once — including the whole back-history of an <c>Off</c>/<c>Optional</c> studio — and the marker is a
/// one-way door. A studio that later switches to <c>Required</c> therefore keeps the seats it was already
/// holding; only bookings made after the switch are reached. Accepted deliberately rather than fixed, which
/// would mean changing when Payments marks an order for every subject kind, not just this one. NOT the
/// residue #4000 cleared: that was a marker burned with no subscriber at all, where nothing had decided.</para>
///
/// <para><b>The cost of that scoping, stated rather than discovered later.</b> Under <c>Off</c>/<c>Optional</c>
/// an unpaid booking is a legal state — the student pays at the desk — so those orders cross the window on
/// merit, are announced, and this handler declines them at the timing gate. That is one outbox row per
/// unpaid booking order, once (the lapse is marked on the order, so it is not re-announced), plus a
/// one-time backfill of the existing history on the first ticks after deploy. It buys the only mechanism
/// that fires without a payment row, which is the defect.</para>
/// </remarks>
public sealed class ReleaseSeatOnOrderUnattemptedHandler : SeatReleaseOnPaymentAbandonmentHandler
{
    public ReleaseSeatOnOrderUnattemptedHandler(
        GetPaymentTimingPolicyQueryHandler timingPolicy,
        GetPractitionerPaymentPolicyQueryHandler practitionerPolicy,
        IBookingRepository bookings,
        GetSlotsByIdsQueryHandler slots,
        CancelBookingHandler cancel,
        IOrderRepository orders,
        IPaymentRepository payments,
        ILogger<ReleaseSeatOnOrderUnattemptedHandler> logger)
        : base(timingPolicy, practitionerPolicy, bookings, slots, cancel, orders, payments, logger)
    {
    }

    public override string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.OrderAbandonedWithoutAttempt).FullName!;

    protected override string ReasonCode => "payment_never_started";

    /// <summary>
    /// The premise of THIS trigger is an absence — "no settlement row was ever created against this order" —
    /// and the sweep measured that absence up to 24 hours before this drains. Any row at all calls it off;
    /// see the base's gate for why that is stricter than an outcome route's.
    /// </summary>
    protected override bool DisqualifiedByAnyAttempt => true;

    /// <summary>
    /// The envelope differs from a payment outcome's and the base cannot read it: there is no
    /// <c>PaymentId</c> to name, and the booking arrives under <c>SubjectRef</c> rather than as a
    /// provider-facing <c>OrderId</c> — a ref this order never had, because no provider was ever called.
    /// </summary>
    /// <remarks>
    /// The event also carries an <c>OrderId</c>, and it is deliberately NOT what is parsed: that is the
    /// Payments-side aggregate id, not the booking. Reading it would parse false on every event and this
    /// handler would silently do nothing — the failure that looks exactly like working correctly, which is
    /// the shape of the bug it exists to fix.
    /// </remarks>
    protected override bool TryReadSubject(string payload, out TenantId tenantId, out Guid bookingId)
    {
        var unattempted = JsonSerializer.Deserialize<OrderUnattemptedPayload>(payload)
            ?? throw new InvalidOperationException("outbox.order_unattempted_unreadable");

        tenantId = new TenantId(unattempted.TenantId.Value);

        // Every announced order reaches this handler, so "not a booking" — a membership purchase — is the
        // ordinary answer here, not an error.
        return BookingPaymentOrderId.TryParseBookingId(unattempted.SubjectRef, out bookingId);
    }

    private sealed record OrderUnattemptedPayload(
        GuidValue TenantId, string SubjectRef, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
