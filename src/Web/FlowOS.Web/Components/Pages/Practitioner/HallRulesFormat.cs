// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Components.Pages.Practitioner;

// #8392 — how the sheet «Правила оренди» and its row on /practitioner/venues write the studio's rules: prices in whole hryvnias (kopecks in the row), a time as «HH:mm»,
// a span of minutes as «30 хв» / «1 год». The evening's end may be 24:00, which a time field cannot show, so it is read and written as «00:00».
public static class HallRulesFormat
{
    private const int MinutesPerDay = 24 * 60;

    public static string Hryvnias(long kopecks) => (kopecks / 100).ToString(CultureInfo.InvariantCulture);

    public static string Price(long kopecks) => string.Create(CultureInfo.InvariantCulture, $"{kopecks / 100} ₴");

    public static long ToKopecks(string hryvnias) => long.Parse(hryvnias, NumberStyles.None, CultureInfo.InvariantCulture) * 100;

    public static string Clock(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    public static string Clock(int minutes) => minutes >= MinutesPerDay ? "00:00" : Clock(TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minutes)));

    public static TimeOnly ParseFrom(string? value, TimeOnly fallback) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : fallback;

    public static int ParseTo(string? value, int fallback) =>
        !TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? fallback
            : time == TimeOnly.MinValue ? MinutesPerDay : time.Hour * 60 + time.Minute;

    // «18–22» for a window on the hour, «18:30–22» otherwise — the way the board writes the evening.
    public static string Window(TimeOnly from, int toMinutes)
    {
        var start = from.Minute == 0 ? from.Hour.ToString(CultureInfo.InvariantCulture) : Clock(from);
        var end = toMinutes % 60 == 0 ? (toMinutes / 60).ToString(CultureInfo.InvariantCulture) : Clock(toMinutes);
        return $"{start}–{end}";
    }

    // «17:00–19:00 = 300 ₴ + 400 ₴.» — the hour before the evening starts and the hour after it, each at its own tariff; null when the evening starts at midnight.
    public static string? Example(TimeOnly from, long hourKopecks, long eveningKopecks) =>
        from.Hour < 1 ? null : $"{Clock(from.AddHours(-1))}–{Clock(from.AddHours(1))} = {Price(hourKopecks)} + {Price(eveningKopecks)}.";

    public static string Minutes(IStringLocalizer localizer, int minutes) =>
        minutes % 60 == 0
            ? localizer["Venues.Rules.Hours", minutes / 60].Value
            : localizer["Venues.Rules.MinutesUnit", minutes].Value;

    public static string CancelWindow(IStringLocalizer localizer, int hours) =>
        hours == 0 ? localizer["Venues.Rules.CancelNone"].Value : localizer["Venues.Rules.CancelValue", hours].Value;

    // The row on the page: «вручну · від 1 год».
    public static string Summary(IStringLocalizer localizer, string confirmation, int minimumMinutes) =>
        localizer["Venues.Rules.Summary",
            string.Equals(confirmation, nameof(Modules.Leasing.Domain.Rentals.ConfirmationMode.Auto), StringComparison.Ordinal)
                ? localizer["Venues.Rules.AutoLower"].Value
                : localizer["Venues.Rules.ManualLower"].Value,
            Minutes(localizer, minimumMinutes)].Value;
}
