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
    // The TERMINAL failure words. `reversed` is not one: it is money returned (#12828). `expired` is terminal for the charge this callback is
    // about, so they belong here rather than with the non-final ones — a charge that expired is not one
    // still in flight. `created`, `processing` and `hold` fall through to Pending: neither applied nor
    // deduped, so the eventual terminal notification still lands.
    private static readonly HashSet<string> FailureStatuses =
        new(StringComparer.OrdinalIgnoreCase) { "failure", "expired" };

    public BillingProvider Provider => BillingProvider.Monobank;

    public BillingCallbackResult Translate(string payload)
    {
        // A body that cannot be decoded at all throws, per the port's contract: it is a bug or a forgery
        // that somehow passed signature verification, not an unrecognized status.
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;

        // OUR merchant reference, echoed back — not Monobank's invoiceId, which means nothing to the
        // reconcile core and cannot be correlated to a subscription.
        return BuildResult(GetString(root, "reference"), root);
    }

    // #5192 — the invoice-status response shares its status vocabulary and card-disclosure shape with the
    // webhook payload Translate reads above (same acquirer, same fields) — BuildResult is the one place
    // that shape is read, so the two can never drift on a field name or the Classify/DisclosedTail rules.
    // OrderId is the CALLER'S (our own pending-charge marker), never read from the body — mirrors Translate's
    // own rule that a provider echoing it differently must not redirect the transition onto another order. A
    // body this cannot parse, or one with no recognizable status, comes back null — the port's "inconclusive,
    // leave the charge in flight" — rather than throwing: unlike Translate's already-signature-verified
    // webhook, this is our own outbound query's response and a malformed one is not evidence of forgery,
    // just of nothing to report yet.
    public BillingCallbackResult? TranslateStatusResponse(string orderId, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var status = GetString(doc.RootElement, "status");
            return string.IsNullOrEmpty(status) ? null : BuildResult(orderId, doc.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static BillingCallbackResult BuildResult(string orderId, JsonElement root)
    {
        var status = GetString(root, "status");
        return new BillingCallbackResult(
            OrderId: orderId,
            StatusKey: status,
            Outcome: Classify(status),
            CardToken: GetOptional(root, "walletData", "cardToken"),
            CardLast: DisclosedTail(GetOptional(root, "paymentInfo", "maskedPan")),
            CardBrand: GetOptional(root, "paymentInfo", "paymentSystem"),
            AmountKopecks: Kopecks(root, "amount"),
            RefundedKopecks: ReturnedKopecks(root));
    }

    private static BillingChargeOutcome Classify(string status)
    {
        if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            return BillingChargeOutcome.Success;

        if (string.Equals(status, "reversed", StringComparison.OrdinalIgnoreCase))
            return BillingChargeOutcome.Refunded;

        return FailureStatuses.Contains(status) ? BillingChargeOutcome.Failure : BillingChargeOutcome.Pending;
    }

    // Monobank's minor units are kopecks already.
    private static long? Kopecks(JsonElement element, string name)
        => element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value)
           && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var kopecks) && kopecks > 0
            ? kopecks
            : null;

    // The returned sum is the sum of the accepted entries of cancelList (DEC-434, the same reading Payments makes).
    private static long? ReturnedKopecks(JsonElement root)
    {
        if (!root.TryGetProperty("cancelList", out var list) || list.ValueKind != JsonValueKind.Array)
            return null;

        var sum = list.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("status", out var s)
                && s.ValueKind == JsonValueKind.String && s.GetString() is "success")
            .Sum(e => Kopecks(e, "amount") ?? 0);
        return sum > 0 ? sum : null;
    }

    // maskedPan is "444444******4444" — Monobank discloses the last FOUR, where LiqPay's mask2 discloses
    // two. The core stores what it is given and never re-derives it, exactly so these two can differ
    // without one acquirer's rule truncating the other's tail into a number no cardholder recognizes.
    // The tail is the DIGITS after the last mask character, not a fixed four: a test-mode maskedPan came back with fewer than four
    // trailing digits, and the fixed cut stored «**42», which «Підписка» drew as «•• **42» (staging walk of #11972, 02.12).
    private static string? DisclosedTail(string? maskedPan)
    {
        if (string.IsNullOrWhiteSpace(maskedPan))
            return null;
        var digits = new string(maskedPan.Trim().Reverse().TakeWhile(char.IsAsciiDigit).Reverse().ToArray());
        return digits.Length is 0 ? null : digits.Length > 4 ? digits[^4..] : digits;
    }

    private static string GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string? GetOptional(JsonElement root, string objectName, string name)
        => root.TryGetProperty(objectName, out var nested)
           && nested.ValueKind == JsonValueKind.Object
           && nested.TryGetProperty(name, out var value)
            ? value.GetString()
            : null;
}
