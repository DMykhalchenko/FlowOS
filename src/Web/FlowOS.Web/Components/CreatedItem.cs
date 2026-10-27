// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Components;

// #8849 / D52-C8 — after creating through a form the person returns to where they began. The calendar is told which day to open and which class to
// highlight; the entry carries the start (returnUrl), the form never guesses it.
public static class CreatedItem
{
    public const string CalendarRoute = "/calendar";
    public const string DateKey = "date";
    public const string CreatedKey = "created";

    public static bool IsCalendar(string? returnUrl) =>
        string.Equals(returnUrl, CalendarRoute, StringComparison.OrdinalIgnoreCase);

    public static string CalendarHref(DateOnly day, Guid? createdId)
    {
        var href = $"{CalendarRoute}?{DateKey}={day:yyyy-MM-dd}";
        return createdId is { } id ? $"{href}&{CreatedKey}={id}" : href;
    }

    // The cell the person began in, with the item just created named: the feed highlights it and offers it in one toast.
    public static string FeedHref(string cellHref, Guid? createdId) =>
        createdId is { } id ? $"{cellHref}{(cellHref.Contains('?') ? '&' : '?')}{CreatedKey}={id}" : cellHref;

    public static DateOnly? DateFrom(NavigationManager nav) =>
        QueryHelpers.ParseQuery(new Uri(nav.Uri).Query).TryGetValue(DateKey, out var value)
        && DateOnly.TryParseExact(value.ToString(), "yyyy-MM-dd", out var day)
            ? day
            : null;

    public static Guid? CreatedFrom(NavigationManager nav) =>
        QueryHelpers.ParseQuery(new Uri(nav.Uri).Query).TryGetValue(CreatedKey, out var value) && Guid.TryParse(value.ToString(), out var id)
            ? id
            : null;
}
