// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// DEC-270, D25-D3/D4 (#7469) — what «Попит» says about a group and where «Створити» takes the host. A group is only ever a time and a format,
// or a discipline, with a count: no name, no id (INV-PRIV-003).
public static class DemandFormatter
{
    public const string WizardRoute = "/admin/schedule/new";

    // Ukrainian plural of «людина»: 2–4 («людини») except 12–14; everything else «людей». A group is never below 3, so «1 людина» does not exist here.
    public static bool UsesFewForm(int people)
    {
        var tail = people % 100;
        var last = people % 10;
        return last is >= 2 and <= 4 && tail is < 12 or > 14;
    }

    public static string DayCode(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "mon",
        DayOfWeek.Tuesday => "tue",
        DayOfWeek.Wednesday => "wed",
        DayOfWeek.Thursday => "thu",
        DayOfWeek.Friday => "fri",
        DayOfWeek.Saturday => "sat",
        _ => "sun",
    };

    public static string FormatCode(SessionFormat format) => format.ToString().ToLowerInvariant();

    public static string TimeText(int hour) => $"{hour:00}:00";

    // «середа · 19:00» — the weekday in the current culture, lower case as on the boards.
    public static string RequestTitle(SessionRequestDemandRow row) =>
        $"{CultureInfo.CurrentCulture.DateTimeFormat.GetDayName(row.Day).ToLower(CultureInfo.CurrentCulture)} · {TimeText(row.Hour)}";

    // From a request row: ?days=wed&from=19:00&format=group. The wizard fills what it understands and the person may change any of it.
    public static string RequestHref(SessionRequestDemandRow row) =>
        $"{WizardRoute}?days={DayCode(row.Day)}&from={TimeText(row.Hour)}&format={FormatCode(row.Format)}";

    // D25-D3 — from a group of the public demand: the wizard with what the group holds. It reads the first day only; the hour is a usual one of the part of the day.
    public static string PublicGroupHref(PublicDemandGroup group)
    {
        var days = string.Join(",", Enum.GetValues<DayOfWeek>()
            .OrderBy(d => ((int)d + 6) % 7)
            .Where(d => group.Days.HasFlag(PublicDemandRules.DayBit(d)))
            .Select(DayCode));
        var hour = group.Part switch { PartsOfDay.Morning => 9, PartsOfDay.Day => 13, _ => 19 };
        return $"{WizardRoute}?discipline={Uri.EscapeDataString(group.Discipline)}&days={days}&from={TimeText(hour)}&format={FormatCode(group.Format)}";
    }

    // From a discipline row: ?discipline=<the name the student declared>. The group's key is the stored name itself.
    public static string DisciplineHref(DisciplineInterestRow row) =>
        $"{WizardRoute}?discipline={Uri.EscapeDataString(row.Discipline)}";
}
