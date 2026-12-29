// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Scheduling;

/// <summary>The week of a leader in one line: «вт і чт, 18:30 · сб, 10:00» (board LeaderCard).</summary>
public static class LeaderWeek
{
    public static DateTime Monday(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    /// <param name="starts">The classes' starts on the studio's clock.</param>
    /// <param name="and">The word that joins the last two days of one hour.</param>
    public static string Line(IEnumerable<DateTimeOffset> starts, string and, CultureInfo culture) =>
        string.Join(" · ", starts.OrderBy(s => s)
            .GroupBy(s => s.ToString("HH:mm", CultureInfo.InvariantCulture))
            .Select(hour => $"{Days([.. hour.Select(s => s.ToString("ddd", culture)).Distinct()], and)}, {hour.Key}"));

    private static string Days(IReadOnlyList<string> days, string and) =>
        days.Count == 1 ? days[0] : $"{string.Join(", ", days.Take(days.Count - 1))} {and} {days[^1]}";
}
