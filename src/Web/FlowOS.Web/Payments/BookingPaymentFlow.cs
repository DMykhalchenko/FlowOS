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
