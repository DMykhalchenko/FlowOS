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

            var invoiceId = root.TryGetProperty("invoiceId", out var invoiceIdEl) ? invoiceIdEl.GetString() ?? string.Empty : string.Empty;
            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() ?? string.Empty : string.Empty;
            var failureCode = root.TryGetProperty("errCode", out var errCodeEl) ? errCodeEl.GetString() : null;

            string? walletCardToken = null, walletId = null, walletStatus = null, walletMaskedPan = null;
            if (root.TryGetProperty("walletData", out var walletEl) && walletEl.ValueKind == JsonValueKind.Object)
            {
                walletCardToken = walletEl.TryGetProperty("cardToken", out var cardTokenEl) ? cardTokenEl.GetString() : null;
                walletId = walletEl.TryGetProperty("walletId", out var walletIdEl) ? walletIdEl.GetString() : null;
                walletStatus = walletEl.TryGetProperty("status", out var walletStatusEl) ? walletStatusEl.GetString() : null;
                walletMaskedPan = walletEl.TryGetProperty("maskedPan", out var maskedPanEl) ? maskedPanEl.GetString() : null;
            }

            payload = new MonobankCallbackPayload(invoiceId, status, failureCode, walletCardToken, walletId, walletStatus, walletMaskedPan);
            return true;
        }
    }
}
