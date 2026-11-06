// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Web.Payments;

/// <summary>
/// How a money amount is written on an INTERNAL/ADMIN surface — no public twin, always shown to the
/// operator who set it or received it: «1 500,50 ₴», always two decimals, grouped thousands. Distinct
/// from <see cref="Money.ToDisplay"/> ("1500.50 UAH"), the internal invariant-culture form this
/// replaces on surfaces the operator actually reads (#5727 — the checkout amount field and the
/// payments feed both rendered a bare/invariant number, not money), and from
/// <see cref="PublicPriceDisplay"/>, which is the VISITOR-facing form (trailing zeros dropped, no
/// grouping) for a price that also appears on a public surface.
///
/// uk-UA's own <see cref="NumberFormatInfo"/> supplies the separators (comma decimal, space grouping)
/// so this stays one source rather than a hand-rolled grouping loop; only the trailing currency mark
/// is appended here, matching <see cref="PublicPriceDisplay"/>'s own "not CurrencySymbol" choice —
/// uk-UA's own symbol renders before the amount, which is not the shape either formatter uses.
/// </summary>
public static class AdminMoneyDisplay
{
    private static readonly CultureInfo UkUa = CultureInfo.GetCultureInfo("uk-UA");

    public static string Format(long kopecks) =>
        Money.FromKopecks(kopecks).Uah.ToString("N2", UkUa) + " ₴";

    // #7354 — the summary and the rows of «Оплати» write whole hryvnias without «,00» («8 450 ₴»), and keep the kopecks only when there are some.
    public static string FormatCompact(long kopecks) =>
        kopecks % 100 == 0
            ? (kopecks / 100).ToString("N0", UkUa) + " ₴"
            : Format(kopecks);

    // Past this a typed value overflows Money.FromUah's checked decimal->long conversion (a render crash, #5607).
    public const decimal MaxUah = long.MaxValue / 100m;

    // #5727 — the reverse of Format for a field money-format.js live-formats («1 200 ₴», «1 200,5 ₴»): keep a leading
    // '-', digits and the LAST comma/dot (the decimal point the person typed; the grouping separator is never a
    // comma or dot), then parse as invariant UAH. The sign survives on purpose — a pasted or script-blocked value can
    // still carry one, and the caller's own "> 0" check is what must see and reject it. Moved here from CheckoutPage
    // (#6362) so the walk-in payment step parses money the same way.
    public static bool TryParseUah(string? text, out decimal amountUah)
    {
        amountUah = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var kept = new string(text.Where(c => char.IsAsciiDigit(c) || c is ',' or '.' or '-').ToArray());
        if (kept.Length == 0) return false;

        var negative = kept.StartsWith('-');
        if (negative) kept = kept[1..];

        var sepIndex = kept.LastIndexOfAny([',', '.']);
        var normalized = sepIndex < 0
            ? kept
            : kept[..sepIndex].Replace(",", "").Replace(".", "") + "." + kept[(sepIndex + 1)..].Replace(",", "").Replace(".", "");

        return decimal.TryParse(
            negative ? "-" + normalized : normalized,
            NumberStyles.Number, CultureInfo.InvariantCulture, out amountUah);
    }

    // A positive whole-kopeck amount, or null: a sub-kopeck value rounds to 0 in Money.FromUah and must not reach a
    // provider as a zero-value charge (#5607).
    public static long? TryParsePositiveKopecks(string? text)
        => TryParseUah(text, out var uah) && uah is > 0 and <= MaxUah && Money.FromUah(uah).Kopecks is > 0 and var kopecks
            ? kopecks
            : null;
}
