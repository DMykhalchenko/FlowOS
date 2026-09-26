// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// DEC-148 rule 2 (#6362) — the order for exactly one walk-in on exactly one class, the twin of
// BookingPaymentOrderId for a participant who has no booking. Attendance must not reference Payments and
// Payments knows nothing about walk-ins, so this opaque subject ref is the ONLY link between a settlement and
// the part it stamps: every consumer that starts from a payment and needs the walk-in back must use this exact
// format, or a paid walk-in silently stays asleep.
//
// Keyed by the PART id, not by (slot, person). Two reasons, both measured:
// - An account merge (DEC-137) re-points a part's subject and never its id, so a person-keyed ref would stop
//   finding its part the moment the payer's accounts are merged.
// - Length. monobank receives this verbatim as merchantPaymInfo.reference, a retry appends ":retry:<32 hex>",
//   and monobank documents no limit. The longest reference staging has had accepted is 83 characters (a
//   booking retry, measured 2026-09-27). "walk-in-" + a Guid is 44 — the booking shape exactly — so a retry is
//   83 too: nothing here is longer than what monobank has already taken from us. A (slot, person) key was 112.
//
// Not in the unattempted-order sweep's prefix list (Program.cs → AddPaymentsInfrastructure), deliberately: an
// unpaid walk-in order stays owed — the class may be paid after it ends — and nothing listens for
// OrderAbandonedWithoutAttempt on it.
public static class WalkInPaymentOrderId
{
    public const string Prefix = "walk-in-";

    public static string For(Guid partId) => Prefix + partId;

    // False — never a throw — for any subject ref this convention did not produce: every consumer sees every
    // payment. The argument is a payment's PROVIDER ORDER REF, which carries a ":retry:<hex>" suffix on a retry,
    // so it is stripped through LiqPayAttemptReference, the class that owns that convention (#3737/#3819).
    public static bool TryParsePartId(string orderId, out Guid partId)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);

        if (subjectRef.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(subjectRef.AsSpan(Prefix.Length), out var parsed))
        {
            partId = parsed;
            return true;
        }

        partId = default;
        return false;
    }
}
