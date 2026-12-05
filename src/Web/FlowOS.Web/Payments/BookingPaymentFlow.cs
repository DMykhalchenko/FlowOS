// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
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

    // No online provider connected. For a FREE class this is simply an unconfigured studio, and the
    // booking page behaving as a plain booking is the honest result — nothing to tell anyone. For a
    // PRICED one it is #5571's blind spot: everything else the owner configured may be correct, and the
    // owner in DEC-094 rule 2's sense can be a practitioner leasing the hall, not the studio being asked —
    // so `OwnerShouldBeTold` also fires here when `Priced` is true.
    NoProvider,

    // The blind spot #2981 closed first: everything the owner configured IS correct, and the class is
    // free, so there is nothing to charge. Always told, regardless of `Priced` (which is always false
    // here by construction — see `Describe`).
    ClassNotPriced,

    // D52-X66 / X66b (#12216) — the payee's online-payment limit for the month is used up and the payer may pay on site instead. The owner sees it in
    // «Оплата» (the counter and the «вичерпано» card), not on each class, so it is never told here. A Required policy never ends here: a payer with no
    // on-site way pays online past the limit.
    OnlineLimitReached,
}

public readonly record struct BookingPaymentFlowResult(BookingPayFlow Flow, BookingPayUnavailableReason Reason, bool Priced)
{
    // #5571 — widened from `Reason == ClassNotPriced` alone. A priced class whose owner has no rail
    // (`NoProvider`) is the SAME blind spot #2981 closed for an unpriced one: everything the owner
    // configured (policy, provider) may be exactly what they intended, or it may be that THIS class's
    // owner — which DEC-094 rule 2 can now resolve to a practitioner leasing the hall, not the studio
    // asking the question — simply never connected a rail of their own. Either way, a priced class that
    // silently collapses to pay-at-studio is indistinguishable from "I chose this", and only telling the
    // owner when the price is zero left the practitioner-owned case untold. `PolicyOff` still never
    // qualifies: that is the owner's own explicit choice, reported ahead of both other reasons in
    // `Describe` below, and there is nothing to explain about a class the owner deliberately priced with
    // no rail attached to charge it.
    public bool OwnerShouldBeTold =>
        Reason == BookingPayUnavailableReason.ClassNotPriced
        || (Reason == BookingPayUnavailableReason.NoProvider && Priced);
}

// #5569 — WHICH DOORS CHARGE. Eight files in `src/Web` reach `CreateBookingCommand` (counted at #6354 —
// recount rather than trust the number), and the answer used to be inferable only by opening each file and noticing whether a checkout appeared anywhere in it.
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
//   CHARGES THROUGH THE PAGE — `PublicBookingGuestRegisterEndpoints`' POST /public/book/register (the
//   phone-code door, #6215). It books, signs the visitor in and redirects to `BookingPage` with `?booked=`,
//   which resumes the owed checkout there. Missing from this register until #6354, and not by coincidence:
//   the resume it relied on never ran, and a door absent from the list is exactly the silent case above.
//
//   CHARGES BY LINK — `TelegramBookingAdapter` (the bot) and `PublicBookingEndpoints`' POST
//   /public/{slug}/book/{slotId} (a JSON API). Neither can render a checkout, so both hand back the
//   provider's hosted checkout as a URL through `SelfServiceBookingCheckout`, which asks the same two
//   `IEventDetailClient` questions the in-app door asks — so the policy, rail and exemptions are decided in
//   one place. Until #6336 these two were listed here as "DOES NOT CHARGE, and cannot", which was never
//   true of the "cannot": a link was always a surface. The unpaid-hold release is still #2951 / #5566's, on
//   every door alike.
//
//   NO POLICY TO CONSULT — and not one of the five, since it reaches `CreateVenuelessBookingCommand`:
//   `VenuelessBookingEndpoints`' POST /venueless-events/{slotId}/book (#5159). The
//   timing policy is the VENUE's (#4544) and a venue-less slot has none, so there is nothing for it to
//   honour; whether a priced venue-less class should charge its owner's rail anyway is a product question
//   this register does not answer.
//
//   DOES NOT CHARGE, by design — `BookingAdminClient` and `BookingEndpoints`' POST /bookings (a host or
//   admin recording a booking for a named client, at the studio's own desk: the money question is already
//   settled off-screen), and `RescheduleClient` (a MOVE, not a new sale — the money rides the original
//   order and a second charge is exactly what ADR-0017 / #3443 exist to prevent). The seeding scenarios
//   under `FlowOS.Web.Seeding` are fixtures, not doors.
//
//   WHAT IS OWED is the same on every door: a newcomer's booking asks `TrialEligibilityLookup`, so its order is the first-class price.
//   The bot, the public POST and both host doors did not ask until #12059 (owner 03.12 for the host doors): a host who took the
//   first-class amount at the desk left the rest of the class price owed.

public static class BookingPaymentFlowResolver
{
    // #5581 — the single home for "can any connected rail actually charge", asked identically by
    // BookingPage.razor, EventDetailClient.ResolvePayFlowAsync, and CreateSlotPage.razor. It used to be
    // a copy of this same lambda at each call site, each with its own comment promising to stay in sync
    // with the others — and one of the three (CreateSlotPage, LiqPay-only) silently fell behind when
    // Monobank was wired in at #5014. A duplicated rule with a warning comment is still a duplicated rule.
    public static bool AnyConnectedRailCanCharge(IEnumerable<PaymentProviderConnectionDto> connections) =>
        connections.Any(c =>
            c.Status == "Connected"
            // #6668 — a seeded demo tenant's placeholder credential is Connected but can never charge; counting it
            // offered «pay now» and let the checkout refuse it (#3881). Decided here, once, for every caller.
            && !c.IsDemoPlaceholder
            && Enum.TryParse<PaymentProvider>(c.Provider, out var provider)
            && provider.IsOnline());

    // Online is only offered when the class is priced AND the studio has an online provider connected —
    // otherwise there is nothing to charge with, so any policy collapses to pay-at-studio. A free class
    // (priced == false) never charges, whatever the policy.
    public static BookingPayFlow Resolve(PaymentTimingPolicy policy, bool priced, bool providerConnected, bool onlineLimitReached = false) =>
        Describe(policy, priced, providerConnected, onlineLimitReached).Flow;

    // Same decision, with the reason kept rather than discarded. The order matters and is deliberate:
    // a policy of Off is the owner's own choice, so it is reported ahead of anything else — a studio that
    // wants no online payment must never be told its classes are unpriced.
    public static BookingPaymentFlowResult Describe(PaymentTimingPolicy policy, bool priced, bool providerConnected, bool onlineLimitReached = false)
    {
        if (policy == PaymentTimingPolicy.Off)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.PolicyOff, priced);

        if (!providerConnected)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.NoProvider, priced);

        if (!priced)
            return new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.ClassNotPriced, priced);

        if (policy == PaymentTimingPolicy.Required)
            return new(BookingPayFlow.OnlineRequired, BookingPayUnavailableReason.None, priced);

        return onlineLimitReached
            ? new(BookingPayFlow.StudioOnly, BookingPayUnavailableReason.OnlineLimitReached, priced)
            : new(BookingPayFlow.Choice, BookingPayUnavailableReason.None, priced);
    }
}
