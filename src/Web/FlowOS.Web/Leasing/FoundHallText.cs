// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Leasing;

/// <summary>The words a «Знайти зал» row says about a number: the distance and the hour price. One place, so the list and the rental sheet (slice 3) cannot say them differently.</summary>
internal static class FoundHallText
{
    /// <summary>«600 м» under a kilometre, «1,2 км» from it — rounded to what a person walking can tell apart (10 m, then 0,1 km).</summary>
    public static string Distance(double km, string metres, string kilometres, CultureInfo culture)
    {
        if (km < 1)
        {
            var rounded = (int)Math.Max(10, Math.Round(km * 1000 / 10) * 10);
            return string.Format(culture, metres, rounded);
        }

        return string.Format(culture, kilometres, Math.Round(km, 1));
    }

    /// <summary>«450» — whole hryvnias when the price is whole, kopecks only when it is not. The one place a hall's money is worded.</summary>
    private static string Amount(long kopecks, CultureInfo culture)
        => kopecks % 100 == 0 ? (kopecks / 100m).ToString("0", culture) : (kopecks / 100m).ToString("0.00", culture);

    /// <summary>«450 ₴/год» — the row's hour price.</summary>
    public static string HourPrice(long kopecks, string perHour, CultureInfo culture)
        => string.Format(culture, perHour, Amount(kopecks, culture));

    /// <summary>«300 / 400 ₴» — a hall's hour and evening price on one line (board W4-01).</summary>
    public static string HourAndEvening(long hourKopecks, long eveningKopecks, CultureInfo culture)
        => Amount(hourKopecks, culture) + " / " + Sum(eveningKopecks, culture);

    /// <summary>«900 ₴» — the sum the sheet shows for a window.</summary>
    public static string Sum(long kopecks, CultureInfo culture) => Amount(kopecks, culture) + " ₴";
}
