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
public static class LiqPayAttemptReference
{
    private const string RetrySeparator = ":retry:";

    public static string NewRetryRef(string subjectRef) => $"{subjectRef}{RetrySeparator}{Guid.NewGuid():N}";

    public static bool BelongsTo(string providerOrderRef, string subjectRef) =>
        providerOrderRef == subjectRef
        || providerOrderRef.StartsWith(subjectRef + RetrySeparator, StringComparison.Ordinal);
}
