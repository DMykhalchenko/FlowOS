// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

// #2950 — how the public booking page presents payment for a class, derived from the studio's
// payment-timing policy, whether the class is priced, and whether an online provider can actually charge.
public enum BookingPayFlow
{
    // Pay at the studio — a plain booking, no online payment step (a free class, a studio with the policy
    // Off, or no connected online provider all collapse here).
    StudioOnly,

    // The student chooses pay-now or pay-at-studio (policy Optional, priced, provider connected).
    Choice,

    // Online prepay only, no pay-at-studio option (policy Required, priced, provider connected).
    OnlineRequired,
}

// #2981 — WHY online payment is not offered. `StudioOnly` was a single answer to three different
// questions, and that is what left a studio owner with no way to tell "I chose this" apart from "the
// thing I configured is not working".
//
// The situation the enum exists for: the owner connects LiqPay, sets a policy, opens their own booking
// page — and there is no payment step. Both things they configured are correct; a third they may not
// associate with payment at all, the class price, silently overrides them. On staging this was not
// hypothetical: the provider was Connected, the policy was set, and 1 of 552 slots carried a price. The
// owner's reasonable reading is "the integration is broken".
public enum BookingPayUnavailableReason
{
    // Online payment is offered — nothing to explain.
    None,

    // The owner chose no online payment. Not a problem, and nothing should nag about it.
    PolicyOff,

    // No online provider connected. The owner has not set payments up; the booking page behaving as a
    // plain booking is the honest result.
    NoProvider,

    // The blind spot: everything the owner configured IS correct, and the class is free, so there is
    // nothing to charge. Only this case warrants telling them, and only where they can act on it.
    ClassNotPriced,
}

public readonly record struct BookingPaymentFlowResult(BookingPayFlow Flow, BookingPayUnavailableReason Reason)
{
    // True only when the owner has done everything payment-related correctly and the class price is what
    // stops the charge. This is the one combination worth surfacing on an OWNER surface — the student's
    // page stays exactly as it is, because from a student's side a free class is simply free.
    public bool OwnerShouldBeTold => Reason == BookingPayUnavailableReason.ClassNotPriced;
}

// #5569 — WHICH DOORS CHARGE. Five call sites in `src/Web` reach `CreateBookingCommand`, and the answer
// used to be inferable only by opening each file and noticing whether a checkout appeared anywhere in it.
// It is written here, once, because the failure it prevents is silent: a door that does not consult the
// policy looks exactly like a door that consulted it and found nothing owed.
//
// Every FlowOS door is book-then-pay — the seat is reserved first and the money follows — so a `Required`
// policy can never mean "refuse the booking". It means "this booking must be ROUTED to a checkout", which
// only a door with a surface to route to can do:
//
//   CHARGES — `BookingPage.razor` (the public storefront) and `EventDetailClient.RegisterAsync` (the
//   in-app door: /calendar, /me/event/{id}, /me/feed). Both resolve the flow through the resolver below,
//   both honour `PayNow`, and both treat `OnlineRequired` as prepay whatever the student picked. #5569
//   is the issue where the second one stopped merely accepting the pay-timing argument and started
//   reading it.
//
//   DOES NOT CHARGE, and cannot — `TelegramBookingAdapter` (the bot has no checkout surface) and
//   `PublicBookingEndpoints`' POST /public/{slug}/book/{slotId} (a JSON API, nothing to redirect). A
//   booking made through either follows the same book-then-pay path and leaves a debt the studio collects
//   like any other. That is a REAL residual gap under `Required`, not a designed exemption: it is the
//   unreleased-unpaid-hold problem, #2951 / #5566, and it is theirs rather than this file's.
//
//   DOES NOT CHARGE, by design — `BookingAdminClient` and `BookingEndpoints`' POST /bookings (a host or
//   admin recording a booking for a named client, at the studio's own desk: the money question is already
//   settled off-screen), and `RescheduleClient` (a MOVE, not a new sale — the money rides the original
//   order and a second charge is exactly what ADR-0017 / #3443 exist to prevent). The seeding scenarios
//   under `FlowOS.Web.Seeding` are fixtures, not doors.

public static class BookingPaymentFlowResolver
{
    // Online is only offered when the class is priced AND the studio has an online provider connected —
    // otherwise there is nothing to charge with, so any policy collapses to pay-at-studio. A free class
    // (priced == false) never charges, whatever the policy.
    public static BookingPayFlow Resolve(PaymentTimingPolicy policy, bool priced, bool providerConnected) =>
        Describe(policy, priced, providerConnected).Flow;

    // Same decision, with the reason kept rather than discarded. The order matters and is deliberate:
    // a policy of Off is the owner's own choice, so it is reported ahead of anything else — a studio that
    // wants no online payment must never be told its classes are unpriced.
    public static BookingPaymentFlowResult Describe(PaymentTimingPolicy policy, bool priced, bool providerConnected)
    {
        if (policy == PaymentTimingPolicy.Off)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.PolicyOff);

        if (!providerConnected)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.NoProvider);

        if (!priced)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.ClassNotPriced);

        return policy == PaymentTimingPolicy.Required
            ? new(BookingPayFlow.OnlineRequired, BookingPayUnavailableReason.None)
            : new(BookingPayFlow.Choice, BookingPayUnavailableReason.None);
    }
}
