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
}
