// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Domain.ValueObjects;

/// <summary>
/// The streak of weeks (#7335, DEC-403; D15-S9, D20-A1): how many calendar weeks in a row, ending now, each hold at least one attended
/// class, and the visits of the last <see cref="Bars"/> weeks — the number and the twelve bars of «Навчання».
/// </summary>
/// <remarks>
/// <para>A week is Monday to Sunday on the given clock (the studio's zone). A full week with no visit breaks the streak; there is no grace
/// week. The week that is still running never breaks it: with no visit yet this week, the streak runs through last week, and the first
/// visit of this week adds one.</para>
/// <para>Presence only (D20-R7, RES-007): what is counted is an attended visit, never what anyone said about the class.</para>
/// <para>Weeks are keyed by their local Monday as a date, not as an instant, so a daylight-saving change inside a week moves nothing.</para>
/// </remarks>
public sealed record WeeklyStreak(int Weeks, IReadOnlyList<int> LastWeeks)
{
    public const int Bars = 12;

    public static WeeklyStreak Of(IEnumerable<DateTimeOffset> attendedAt, TimeZoneInfo zone, DateTimeOffset now)
    {
        var current = WeekOf(now, zone);
        var visitsPerWeek = attendedAt
            .Select(at => WeekOf(at, zone))
            .Where(week => week <= current)
            .GroupBy(week => week)
            .ToDictionary(g => g.Key, g => g.Count());

        var lastWeeks = Enumerable.Range(0, Bars)
            .Select(i => visitsPerWeek.GetValueOrDefault(current.AddDays(-7 * (Bars - 1 - i))))
            .ToList();

        var cursor = visitsPerWeek.ContainsKey(current) ? current : current.AddDays(-7);
        var weeks = 0;
        while (visitsPerWeek.ContainsKey(cursor))
        {
            weeks++;
            cursor = cursor.AddDays(-7);
        }

        return new WeeklyStreak(weeks, lastWeeks);
    }

    /// <summary>The local Monday of the week the instant falls in.</summary>
    public static DateOnly WeekOf(DateTimeOffset instant, TimeZoneInfo zone)
    {
        var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
        var sinceMonday = ((int)day.DayOfWeek + 6) % 7;
        return day.AddDays(-sinceMonday);
    }
}
