// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Platform.Application.Billing;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// LiqPay's half of the callback contract (#5041): base64 JSON with LiqPay's field names, and LiqPay's
// status vocabulary. Every word in this file used to live in ReconcileBillingWebhookHandler; moving it
// here is what makes a second acquirer four-classes-plus-a-case rather than a rewrite of the reconcile
// core (ADR-0020).
public sealed class LiqPayBillingCallbackTranslator : IBillingCallbackTranslator
{
    // The terminal FAILURE words. Everything not named here or below is non-final — "processing",
    // "wait_secure", "hold_wait", and post-success events like "reversed"/"expired", which this slice does
    // NOT yet handle. Treating them as pending is what keeps a reversal from being mis-read as a renewal
    // charge-failure that would wrongly start dunning.
    private static readonly HashSet<string> FailureStatuses = new(StringComparer.OrdinalIgnoreCase) { "failure", "error" };

    private readonly BillingReconcileOptions _options;

    public LiqPayBillingCallbackTranslator(BillingReconcileOptions options) => _options = options;

    public BillingProvider Provider => BillingProvider.LiqPay;

    public BillingCallbackResult Translate(string payload)
    {
        var json = Encoding.UTF8.GetString(Convert.FromBase64String(payload));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var status = GetString(root, "status");
        return new BillingCallbackResult(
            OrderId: GetString(root, "order_id"),
            StatusKey: status,
            Outcome: Classify(status),
            CardToken: GetOptional(root, "token"),
            CardLast: DisclosedTail(GetOptional(root, "sender_card_mask2")),
            CardBrand: GetOptional(root, "sender_card_type"));
    }

    // The LiqPay server-API status response is plain JSON (not base64) carrying the same status vocabulary
    // the webhook does. Malformed JSON is "unknown" — leave the charge in flight — never a failure, because
    // a status query that could not be read has told us nothing about whether the money moved.
    public BillingCallbackResult? TranslateStatusResponse(string orderId, string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("status", out var status) || status.GetString() is not { } word)
                return null;

            return new BillingCallbackResult(orderId, word, Classify(word));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private BillingChargeOutcome Classify(string status)
    {
        if (string.Equals(status, "success", StringComparison.OrdinalIgnoreCase))
            return BillingChargeOutcome.Success;

        // "sandbox" would activate a REAL subscription, so it counts as success only where explicitly
        // allowed (non-prod). In production it is inert — non-terminal, so it neither transitions nor
        // dedups (#3211). Prod never sends it; this is defense in depth against a stray one.
        if (string.Equals(status, "sandbox", StringComparison.OrdinalIgnoreCase))
            return _options.AllowSandboxSuccess ? BillingChargeOutcome.Success : BillingChargeOutcome.Pending;

        if (FailureStatuses.Contains(status))
            return BillingChargeOutcome.Failure;

        return BillingChargeOutcome.Pending;
    }

    // sender_card_mask2 is "473118*50" — six BIN digits, a "*", then only the last TWO digits, which is all
    // LiqPay discloses (the mirrored Payments callback reads the same two). So the tail is the trailing two
    // chars, never four — [^4..] would return "8*50", a "*" and a BIN digit. Anything shorter than that
    // discloses nothing usable and comes back null, which the core renders as its own placeholder.
    private static string? DisclosedTail(string? cardMask)
        => string.IsNullOrWhiteSpace(cardMask) || cardMask.Length < 2 ? null : cardMask[^2..];

    private static string GetString(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() ?? string.Empty : string.Empty;

    private static string? GetOptional(JsonElement root, string name)
        => root.TryGetProperty(name, out var value) ? value.GetString() : null;
}
