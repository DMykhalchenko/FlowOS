// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Orders;

// #3655 — a Payment's ProviderOrderRef is EITHER a booking's raw subject ref (the first attempt under it)
// OR that subject ref plus a retry suffix (every attempt minted after the previous one aged past Pending).
// This is the only place that convention is written down; every reader of a ProviderOrderRef must go
// through here rather than re-deriving the shape.
//
// Why this exists at all, not just "most recent attempt on the order": an Order can carry MULTIPLE subject
// refs over its lifetime (RepointSubject, #3443 — a rescheduled booking). Rows from a PREVIOUS subject ref
// must not count as an attempt "under" the CURRENT one, or a repointed-but-unpaid order would see the old
// booking's stale row and wrongly refuse (or wrongly report) a checkout for the new one. Matching on the
// subject ref itself — not merely "this order's newest row" — is what keeps that boundary intact now that
// a retry's reference is no longer identical to the subject ref it was minted under.
//
// #6396 (DEC-150) — a desk settlement past the first on a subject carries "{subjectRef}:desk:{n}". It is not an
// online attempt, so BelongsTo leaves it out; it maps back to its subject all the same, so SubjectRefOf strips it.
public static class LiqPayAttemptReference
{
    private const string RetrySeparator = ":retry:";
    private const string DeskSeparator = ":desk:";

    public static string NewRetryRef(string subjectRef) => $"{subjectRef}{RetrySeparator}{Guid.NewGuid():N}";

    // #6407 — a retry reference DERIVED from the attempts already recorded under the subject, never random, for the
    // host-initiated terminal rail: two concurrent "charge again" taps after a declined card derive the SAME
    // reference, so uq_payments_tenant_order_id refuses the second — #4671's double-tap guard, extended to
    // retries. A random suffix would let both insert and open two live charges on one order. Still a retry ref:
    // BelongsTo and SubjectRefOf read it like any other.
    public static string NumberedRetryRef(string subjectRef, int priorAttempts) => $"{subjectRef}{RetrySeparator}{priorAttempts + 1}";

    // Derived from the desk rows already recorded, never random: two concurrent taps derive the same reference, and
    // uq_payments_tenant_order_id refuses the second — #4671's double-tap guard, kept.
    public static string DeskRef(string subjectRef, int priorDeskSettlements) => $"{subjectRef}{DeskSeparator}{priorDeskSettlements + 1}";

    public static bool IsDeskRefUnder(string providerOrderRef, string subjectRef) =>
        providerOrderRef.StartsWith(subjectRef + DeskSeparator, StringComparison.Ordinal);

    public static bool BelongsTo(string providerOrderRef, string subjectRef) =>
        providerOrderRef == subjectRef
        || providerOrderRef.StartsWith(subjectRef + RetrySeparator, StringComparison.Ordinal);

    /// <summary>
    /// The SUBJECT REF a provider reference was minted under, with any retry suffix removed.
    ///
    /// <para><b>The other direction of <see cref="BelongsTo"/>, and the one every event CONSUMER needs</b>
    /// (#3737). <c>BelongsTo</c> answers "is this ref under that subject?" — usable only by a caller that
    /// already knows the subject. A consumer reacting to <c>PaymentCompleted</c>/<c>PaymentFailed</c>/
    /// <c>PaymentExpired</c> has the opposite problem: it holds the provider ref and must recover the
    /// subject from it. Without this, such a consumer re-derives the shape by parsing the raw ref — which
    /// is exactly what this class's opening comment forbids, and it fails on precisely the refs that carry
    /// a suffix.</para>
    ///
    /// <para><b>The failure it removes is silent and expensive:</b> a first checkout that expires is
    /// ordinary (<c>PaymentExpiryWorker</c> flips Pending → Expired on a timer), so the client presses pay
    /// again and THAT attempt carries the suffix. A consumer parsing the raw ref reads the successful
    /// retry as "not mine", returns without a word, and the money is taken while the thing paid for is
    /// never granted.</para>
    /// </summary>
    public static string SubjectRefOf(string providerOrderRef)
    {
        var separator = providerOrderRef.IndexOf(RetrySeparator, StringComparison.Ordinal);
        if (separator < 0)
            separator = providerOrderRef.IndexOf(DeskSeparator, StringComparison.Ordinal);
        return separator < 0 ? providerOrderRef : providerOrderRef[..separator];
    }
}
