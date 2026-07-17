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

public static class BookingPaymentFlowResolver
{
    // Online is only offered when the class is priced AND the studio has an online provider connected —
    // otherwise there is nothing to charge with, so any policy collapses to pay-at-studio. A free class
    // (priced == false) never charges, whatever the policy.
    public static BookingPayFlow Resolve(PaymentTimingPolicy policy, bool priced, bool providerConnected)
    {
        var onlineAvailable = priced && providerConnected;
        if (!onlineAvailable || policy == PaymentTimingPolicy.Off)
            return BookingPayFlow.StudioOnly;

        return policy == PaymentTimingPolicy.Required
            ? BookingPayFlow.OnlineRequired
            : BookingPayFlow.Choice;
    }
}
