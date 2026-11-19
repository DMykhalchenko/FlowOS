// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5887 — the same field shape PaymentEndpoints.cs pulls off the live webhook's JSON body
// (invoiceId/status/errCode/walletData.*), re-derivable here because the replay sweep only has a
// STORED raw body string to work from, not the original HTTP request. Parsing only — this carries
// no verification of its own; TryParse succeeding says nothing about whether the body is genuine.
public sealed record MonobankCallbackPayload(
    string InvoiceId, string Status, string? FailureCode,
    string? WalletCardToken, string? WalletId, string? WalletStatus, string? WalletMaskedPan)
{
    // monobank's `amount` is the invoice amount in kopecks. Null when absent or not an integer, which the
    // caller reads as "not reported" (#5889).
    public static long? ReadAmountKopecks(string rawBody)
    {
        try
        {
            using var doc = JsonDocument.Parse(rawBody);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("amount", out var amount)
                && amount.ValueKind == JsonValueKind.Number
                && amount.TryGetInt64(out var kopecks)
                    ? kopecks
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool TryParse(string rawBody, out MonobankCallbackPayload? payload)
    {
        payload = null;

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawBody);
        }
        catch (JsonException)
        {
            return false;
        }

        using (doc)
        {
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;

            // #10905 (audit A, B10) — GetString() THROWS on a value that is not a string, and this body is read before the signature is checked by an
            // anonymous caller: `{"status":1}` was a 500 (the platform-wide IP-ban hazard #4318 closed for non-JSON bodies). A number is read as its text, a
            // null as nothing; an identifying field that is an object or an array makes the body unusable, an optional one is simply absent.
            if (!TryReadScalar(root, "invoiceId", out var invoiceId) || !TryReadScalar(root, "status", out var status))
                return false;

            TryReadScalar(root, "errCode", out var failureCode);

            string? walletCardToken = null, walletId = null, walletStatus = null, walletMaskedPan = null;
            if (root.TryGetProperty("walletData", out var walletEl) && walletEl.ValueKind == JsonValueKind.Object)
            {
                TryReadScalar(walletEl, "cardToken", out walletCardToken);
                TryReadScalar(walletEl, "walletId", out walletId);
                TryReadScalar(walletEl, "status", out walletStatus);
                TryReadScalar(walletEl, "maskedPan", out walletMaskedPan);
            }

            invoiceId ??= string.Empty;
            status ??= string.Empty;
            payload = new MonobankCallbackPayload(invoiceId, status, failureCode, walletCardToken, walletId, walletStatus, walletMaskedPan);
            return true;
        }
    }

    // A missing or null property is «nothing» (true, null); a string or a number is its text (true); anything else (object, array, bool) is not a scalar (false).
    private static bool TryReadScalar(JsonElement parent, string name, out string? value)
    {
        value = null;
        if (!parent.TryGetProperty(name, out var element))
            return true;

        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                value = element.GetString();
                return true;
            case JsonValueKind.Number:
                value = element.GetRawText();
                return true;
            case JsonValueKind.Null:
                return true;
            default:
                return false;
        }
    }
}
