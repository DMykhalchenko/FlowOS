// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Scheduling;

// D52-G1 — the words the picked days are read in, one source for the counter under the calendar, the «Коли» / «Скільки» rows of the live card and the review: «пн і ср»,
// «7 лист. – 16 груд.», «25 лист. знято, 7 лист. додано». Pure, so the three places cannot say it three ways.
internal static class EventWizardDaysText
{
    // The weekdays of the class, Monday first, short: one → «пн», two → «пн і ср», more → «пн, ср і пт». They are the weekdays the class days fall on — the lit pills (D52-G1a): a day tapped on by hand adds its weekday,
    // so the board reads «пн, ср і сб» after «7 лист. додано».
    public static string Weekdays(EventWizardModel model, IStringLocalizer<SharedResource> shared)
    {
        var chosen = model.Days.Select(d => d.DayOfWeek).Distinct().ToList();
        var names = chosen.OrderBy(d => ((int)d + 6) % 7).Select(ShortDay).ToList();
        return names.Count switch
        {
            0 => string.Empty,
            1 => names[0],
            _ => $"{string.Join(", ", names.Take(names.Count - 1))} {shared["Wizard.When.And"].Value} {names[^1]}",
        };
    }

    // The first and the last class: «7 лист. – 16 груд.», one date when there is one class.
    public static string Span(IReadOnlyList<DateOnly> days)
    {
        if (days.Count == 0)
            return string.Empty;

        return days.Count == 1 ? Short(days[0]) : $"{Short(days[0])} – {Short(days[^1])}";
    }

    public static string Count(IStringLocalizer<SharedResource> shared, int n) => ProfileMetaFormatter.Plural(shared, "Wizard.When.Count", n);

    // The word the big number of the counter stands in front of («занять»), without the number.
    public static string Word(IStringLocalizer<SharedResource> shared, int n) => ProfileMetaFormatter.Plural(shared, "Wizard.When.Word", n);

    // What the person changed by hand over the weekdays and «До»; empty when nothing.
    public static string Manual(EventWizardModel model, IStringLocalizer<SharedResource> shared)
    {
        var parts = new List<string>();
        if (model.RemovedDays.Count > 0)
            parts.Add($"{string.Join(", ", model.RemovedDays.Select(Short))} {shared["Wizard.When.Removed"].Value}");
        if (model.AddedDays.Count > 0)
            parts.Add($"{string.Join(", ", model.AddedDays.Select(Short))} {shared["Wizard.When.Added"].Value}");

        return string.Join(", ", parts);
    }

    public static string Short(DateOnly day) => day.ToString("d MMM", CultureInfo.CurrentUICulture);

    public static string ShortDay(DayOfWeek day) => CultureInfo.CurrentUICulture.DateTimeFormat.GetAbbreviatedDayName(day);
}
