// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;

namespace FlowOS.Web.Payments;

// #5626 — Order.Description carries either a real slot title (already whatever language the studio
// entered it in — never touched here) or one of a small, fixed set of synthetic English fallbacks
// OrderOnBookingConfirmedHandler writes when there is no slot price to name ("Booking" for a
// no-charge/comp order, "Trial class (discounted)" for a discounted trial claim). Those two literals
// leaked straight to PaymentFeedItem/DebtFeedItem/CreditFeedItem's Title and to
// PaymentDetail/DebtDetail/CreditDetail's hero-sub — the only unlocalized fixed vocabulary in the
// «Оплати» cell, sitting beside PaymentStatusFormatter/DebtStateFormatter/CreditStateFormatter, which
// already localize every OTHER fixed word this cell shows. Unknown text (a real slot title) passes
// through unchanged — this is a lookup, never a translator.
internal static class PaymentDescriptionFormatter
{
    public static string Localize(string description) => description switch
    {
        "Booking" => AdminText.Get("PaymentDescription.Booking"),
        "Trial class (discounted)" => AdminText.Get("PaymentDescription.TrialDiscounted"),
        _ => description,
    };
}
