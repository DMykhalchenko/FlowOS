// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Web.Payments;

/// <summary>
/// How a price is written on a PUBLIC surface: «888 ₴», «1 200 ₴», «450.5 ₴» — trailing zeros dropped, thousands
/// grouped and the hryvnia sign attached by non-breaking spaces, as the boards draw it (#8437), so a price never
/// breaks across a line. Deliberately not <see cref="Money.ToDisplay"/> ("888.00 UAH"), which is the
/// internal/admin form; the discovery and booking pages a visitor sees have always used this shape. It lived
/// twice inside BookingPage (#2982) and was needed a third time by the public class cards (#3391) — one
/// formatter, so the price cannot read differently on the card than on the page it links to.
///
/// #4023 widened the rule from "public surface" to "any surface showing a price a VISITOR also sees". The
/// «Види абонементів» admin feed cell is the first such caller: a membership plan is priced by the operator there and
/// read by the visitor on /s/{slug} and /s/{slug}/buy/{planId}, so «2400.00 UAH» on one screen and «2400 ₴»
/// on the other are two prices for one plan to the only person who looks at both. The internal/admin form
/// still applies to money with no public twin — a payment, a debt, an order line.
///
/// The invariant decimal separator on a Ukrainian-locale surface is INHERITED from those two call sites, not
/// chosen here. Making it culture-aware is a real question, but it silently changes the booking page too —
/// so change it as its own decision with the owner, not as a cleanup of this helper.
/// </summary>
public static class PublicPriceDisplay
{
    private const string NonBreakingSpace = "\u00A0";

    private static readonly NumberFormatInfo Grouped = new()
    {
        NumberGroupSeparator = NonBreakingSpace,
        NumberDecimalSeparator = ".",
        NumberGroupSizes = [3],
    };

    public static string Format(long kopecks) =>
        Money.FromKopecks(kopecks).Uah.ToString("#,0.##", Grouped) + NonBreakingSpace + "₴";
}
