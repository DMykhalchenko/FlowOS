// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Modules.Payments.Application.Commands;

// #11072 — the trailing digits of a card, as far as a provider's own mask discloses them. The mask is the only thing read: no BIN, no
// brand, no full number, and nothing here is logged. An unusable mask is «not disclosed» (null), never a guess.
public static class CardLastDigits
{
    // monobank's invoice status / webhook body: paymentInfo.maskedPan, "444403******1902" — the last four.
    public static string? FromMonobankBody(string? rawBody)
    {
        if (string.IsNullOrWhiteSpace(rawBody))
            return null;

        try
        {
            using var document = JsonDocument.Parse(rawBody);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("paymentInfo", out var info) && info.ValueKind == JsonValueKind.Object
                && info.TryGetProperty("maskedPan", out var mask) && mask.ValueKind == JsonValueKind.String
                    ? Tail(mask.GetString(), 4)
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // LiqPay's sender_card_mask2, "473118*50" — it discloses only the last TWO digits (the Platform billing translator says the same).
    public static string? FromLiqPayMask(string? mask) => Tail(mask, 2);

    private static string? Tail(string? mask, int length) =>
        mask is not null && mask.Length >= length && mask[^length..].All(char.IsAsciiDigit) ? mask[^length..] : null;
}
