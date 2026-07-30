using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Web.Payments;

/// <summary>
/// How a price is written on a PUBLIC surface: «888 ₴», «450.5 ₴» — trailing zeros dropped, hryvnia sign,
/// no digit grouping. Deliberately not <see cref="Money.ToDisplay"/> ("888.00 UAH"), which is the
/// internal/admin form; the discovery and booking pages a visitor sees have always used this shape. It lived
/// twice inside BookingPage (#2982) and was needed a third time by the public class cards (#3391) — one
/// formatter, so the price cannot read differently on the card than on the page it links to.
///
/// The invariant decimal separator on a Ukrainian-locale surface is INHERITED from those two call sites, not
/// chosen here. Making it culture-aware is a real question, but it silently changes the booking page too —
/// so change it as its own decision with the owner, not as a cleanup of this helper.
/// </summary>
public static class PublicPriceDisplay
{
    public static string Format(long kopecks) =>
        Money.FromKopecks(kopecks).Uah.ToString("0.##", CultureInfo.InvariantCulture) + " ₴";
}
