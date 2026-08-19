// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The correlation carried in the provider order_id across the async billing boundary (#3180d). A charge is
// initiated in one request (a hosted capture in the browser, a renewal by the scheduler) and its
// authoritative result arrives LATER on an unauthenticated webhook — the order_id is the only thing that
// crosses, so it must carry everything the reconciler needs to find the right Subscription and apply the
// right transition: the purpose (Capture vs Renewal) and the discriminated subject (Kind + Guid).
//
// A pure value with no provider knowledge: the caller building a BillingChargeContext.OrderId encodes one,
// and ReconcileBillingWebhookHandler decodes the string LiqPay echoes back. The trailing Nonce makes each
// charge's order_id distinct so the reconcile dedup (keyed by order_id + status) never conflates two
// separate charges for the same subject.
//
// Format: "plat:{purpose}:{kind}:{subjectId:N}:{nonce}" — colon-delimited, subject Guid as 32 hex digits.
// Matched by NAME, not ordinal (see BillingChargePurpose): a stored order_id never outlives one charge, so
// there is nothing to relabel.
public readonly record struct BillingOrderReference(BillingChargePurpose Purpose, SubscriptionSubject Subject, string Nonce)
{
    private const string Prefix = "plat";
    private const char Separator = ':';

    // A fresh reference for a new charge — a random nonce guarantees a unique order_id even for repeated
    // charges of the same purpose against the same subject.
    public static BillingOrderReference New(BillingChargePurpose purpose, SubscriptionSubject subject)
        => new(purpose, subject, Guid.NewGuid().ToString("N"));

    public string ToOrderId()
        => string.Join(
            Separator,
            Prefix,
            Purpose.ToString().ToLowerInvariant(),
            Subject.Kind.ToString().ToLowerInvariant(),
            Subject.Id.ToString("N"),
            Nonce);

    public static bool TryParse(string? orderId, out BillingOrderReference reference)
    {
        reference = default;
        if (string.IsNullOrWhiteSpace(orderId))
            return false;

        var parts = orderId.Split(Separator);
        if (parts.Length != 5 || parts[0] != Prefix)
            return false;

        if (!Enum.TryParse<BillingChargePurpose>(parts[1], ignoreCase: true, out var purpose))
            return false;
        if (!Enum.TryParse<SubscriptionSubjectKind>(parts[2], ignoreCase: true, out var kind))
            return false;
        if (!Guid.TryParseExact(parts[3], "N", out var subjectId))
            return false;
        if (string.IsNullOrEmpty(parts[4]))
            return false;

        reference = new BillingOrderReference(purpose, new SubscriptionSubject(kind, subjectId), parts[4]);
        return true;
    }
}
