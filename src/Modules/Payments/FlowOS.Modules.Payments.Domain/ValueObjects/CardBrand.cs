// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// Canonical card-brand display strings plus the two detection paths the integrated providers give us:
// monobank derives the brand from the card BIN (the leading digit of the masked PAN), while LiqPay
// hands over its own brand token (sender_card_type). Centralised here so a new brand or BIN range is a
// single edit — previously each callback handler carried its own divergent, in-isolation-untestable
// private method (#2371). Last-N extraction stays provider-specific (different mask formats) and lives
// with each parser; only brand resolution is shared.
public static class CardBrand
{
    public const string Visa = "Visa";
    public const string Mastercard = "Mastercard";
    public const string Unknown = "Unknown";

    // AUD-PAYM-027 / #9069 — the display carries a brand the system knows, never free text a provider (or a bug) put there.
    public static bool IsKnown(string? brand) => brand is Visa or Mastercard or Unknown;

    // BIN scheme by leading digit — 4 = Visa, 5 = Mastercard, the two schemes monobank issues on.
    public static string FromBin(char binLeadingDigit) => binLeadingDigit switch
    {
        '4' => Visa,
        '5' => Mastercard,
        _ => Unknown,
    };

    // The provider's own brand token (LiqPay sender_card_type: "visa" / "mc" / "mastercard"). Trimmed
    // and case-folded so a provider casing change ("VISA") still resolves rather than falling to Unknown.
    public static string FromProviderName(string? providerBrand) => providerBrand?.Trim().ToLowerInvariant() switch
    {
        "visa" => Visa,
        "mc" or "mastercard" => Mastercard,
        _ => Unknown,
    };
}
