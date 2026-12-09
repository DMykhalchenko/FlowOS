// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Payments.Application.Commands;

/// <summary>
/// #4318 / #10937 B6 — LiqPay's <c>data</c> field: base64 of a JSON object, read by the webhook endpoint AND by the replay of a queued callback, so the two cannot drift.
/// <c>order_id</c> and <c>status</c> are required — a payload missing either cannot identify a payment, and reading them as empty strings would send the handler looking for an order that was never named.
/// </summary>
public sealed record LiqPayCallbackPayload(
    string OrderId, string Status, string? FailureCode,
    string? CardToken, string? CardMask, string? CardBrand, long? AmountKopecks, long? RefundAmountKopecks = null)
{
    public static bool TryParse(string data, out LiqPayCallbackPayload payload)
    {
        payload = new LiqPayCallbackPayload(string.Empty, string.Empty, null, null, null, null, null);

        var buffer = new byte[data.Length];
        if (!Convert.TryFromBase64String(data, buffer, out var written))
            return false;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(Encoding.UTF8.GetString(buffer, 0, written));
        }
        catch (JsonException)
        {
            return false;
        }

        using (document)
        {
            var root = document.RootElement;
            // A well-formed scalar (5, "x") parses fine and then throws on the first property read, so the object check belongs here.
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("order_id", out var order) || order.ValueKind != JsonValueKind.String
                || !root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.String)
                return false;

            payload = new LiqPayCallbackPayload(
                order.GetString() ?? string.Empty,
                status.GetString() ?? string.Empty,
                ReadString(root, "err_code"),
                // Present only on an action:pay + recurringbytoken:1 checkout's callback (#2296/DEC-067) — LiqPay's reusable-token fields for a saved card.
                ReadString(root, "token"),
                ReadString(root, "sender_card_mask2"),
                ReadString(root, "sender_card_type"),
                // #5889 — a hryvnia decimal; anything else is "not reported", never a mismatch.
                root.TryGetProperty("amount", out var amount) && amount.ValueKind == JsonValueKind.Number && amount.TryGetDecimal(out var hryvnias)
                    ? ProviderReportedAmount.FromHryvnias(hryvnias)
                    : null,
                // #12367 — «Сума повернення» of the callback: what went back, a hryvnia decimal; absent or not a number is "not reported".
                root.TryGetProperty("refund_amount", out var refund) && refund.ValueKind == JsonValueKind.Number && refund.TryGetDecimal(out var refundHryvnias)
                    ? ProviderReportedAmount.FromHryvnias(refundHryvnias)
                    : null);
            return true;
        }

        static string? ReadString(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }
}
