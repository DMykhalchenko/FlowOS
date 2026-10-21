// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// The hours of a day the week grid shows without scrolling (board DeskCalWeekHours): the rest of the day is reached by scrolling the grid. «Авто» follows the week's classes, «Свої» is the person's own pair.
internal static class WeekVisibleHours
{
    public const int MinSpan = 8;

    // A week with no class: the board's 08–20.
    public static readonly (int From, int To) Empty = (8, 20);

    // From the hour before the first class to the hour after the last, never fewer than MinSpan hours. «Before the first» is its start hour − 1; «after the last» is the line
    // that closes the last START hour, and never above where the latest class ends, so no block is cut. A span that is too short grows at its end first, then at its start.
    public static (int From, int To) Auto(IReadOnlyList<(int StartHour, int EndHour)> classes)
    {
        if (classes.Count == 0)
            return Empty;
        var from = Math.Max(0, classes.Min(c => c.StartHour) - 1);
        var to = Math.Min(24, Math.Max(classes.Max(c => c.StartHour) + 1, classes.Max(c => c.EndHour)));
        return Fit(from, to);
    }

    // The person's own pair, made valid: «Від» in 0–23, «До» after it, never fewer than MinSpan hours.
    public static (int From, int To) Own(int from, int to) => Fit(Math.Clamp(from, 0, 23), Math.Clamp(to, 1, 24));

    private static (int From, int To) Fit(int from, int to)
    {
        if (to <= from)
            to = Math.Min(24, from + 1);
        while (to - from < MinSpan)
        {
            if (to < 24)
                to++;
            else if (from > 0)
                from--;
            else
                break;
        }

        return (from, to);
    }

    public static string Format((int From, int To) range) => $"{range.From:00}–{range.To:00}";
}
