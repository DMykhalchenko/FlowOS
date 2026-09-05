// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// Monobank's half of the callback contract (#5162) — the fourth seam of an acquirer (ADR-0020, #5041).
// Plain JSON, not base64; its own field names; its own status vocabulary. Nothing here reaches the
// reconcile core, which works only on BillingCallbackResult.
public sealed class MonobankBillingCallbackTranslator : IBillingCallbackTranslator
{
    // The TERMINAL failure words. `reversed` and `expired` are terminal for the charge this callback is
    // about, so they belong here rather than with the non-final ones — a charge that expired is not one
    // still in flight. `created`, `processing` and `hold` fall through to Pending: neither applied nor
    // deduped, so the eventual terminal notification still lands.
    private static readonly HashSet<string> FailureStatuses =
        new(StringComparer.OrdinalIgnoreCase) { "failure", "reversed", "expired" };

    public BillingProvider Provider => BillingProvider.Monobank;

    public BillingCallbackResult Translate(string payload)
    {
        // A body that cannot be decoded at all throws, per the port's contract: it is a bug or a forgery
        // that somehow passed signature verification, not an unrecognized status.
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var status = GetString(root, "status");

        return new BillingCallbackResult(
            // OUR merchant reference, echoed back — not Monobank's invoiceId, which means nothing to the
            // reconcile core and cannot be correlated to a subscription.
            OrderId: GetString(root, "reference"),
            StatusKey: status,
            Outcome: Classify(status),
            CardToken: GetOptional(root, "walletData", "cardToken"),
            CardLast: DisclosedTail(GetOptional(root, "paymentInfo", "maskedPan")),
            CardBrand: GetOptional(root, "paymentInfo", "paymentSystem"));
    }

    // #5162 — there is no status re-query on this acquirer: Monobank looks an invoice up by ITS invoiceId,
    // which platform billing does not persist, so MonobankBillingProvider.BuildStatusRequest refuses and
    // nothing ever reaches here. Null is the port's "inconclusive — leave the charge in flight", which is
    // also the honest answer for a query that was never made.
    public BillingCallbackResult? TranslateStatusResponse(string orderId, string body) => null;

    private static BillingChargeOutcome Classify(string status)
    {
        if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            return BillingChargeOutcome.Success;

        return FailureStatuses.Contains(status) ? BillingChargeOutcome.Failure : BillingChargeOutcome.Pending;
    }

    // maskedPan is "444444******4444" — Monobank discloses the last FOUR, where LiqPay's mask2 discloses
    // two. The core stores what it is given and never re-derives it, exactly so these two can differ
    // without one acquirer's rule truncating the other's tail into a number no cardholder recognizes.
    private static string? DisclosedTail(string? maskedPan)
        => string.IsNullOrWhiteSpace(maskedPan) || maskedPan.Length < 4 ? null : maskedPan[^4..];

    private static string GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string? GetOptional(JsonElement root, string objectName, string name)
        => root.TryGetProperty(objectName, out var nested)
           && nested.ValueKind == JsonValueKind.Object
           && nested.TryGetProperty(name, out var value)
            ? value.GetString()
            : null;
}
