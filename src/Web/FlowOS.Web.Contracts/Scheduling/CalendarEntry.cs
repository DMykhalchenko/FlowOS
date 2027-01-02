// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Scheduling;

/// <summary>A booked class as an event of the person's own calendar (#7235, #14103): what is written there, and the two forms a page can hand it over in.</summary>
public sealed record CalendarEntry(Guid SlotId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, string? Place, string Description, string Link)
{
    private const string Stamp = "yyyyMMdd'T'HHmmss'Z'";

    /// <summary>The address of the class on the site.</summary>
    public static string LinkOf(string siteBaseUri, Guid slotId) => $"{siteBaseUri.TrimEnd('/')}/me/event/{slotId}";

    /// <summary>The page of Google Calendar with the event filled in.</summary>
    public string GoogleHref =>
        $"https://calendar.google.com/calendar/render?action=TEMPLATE&text={Uri.EscapeDataString(Title)}&dates={Uri.EscapeDataString($"{At(StartUtc)}/{At(EndUtc)}")}&location={Uri.EscapeDataString(Place ?? string.Empty)}&details={Uri.EscapeDataString(Description)}";

    /// <summary>A one-event file, as an address of its own: the endpoint of a studio is keyed by a slug, which a class with no studio does not have.</summary>
    public string IcsHref => "data:text/calendar;charset=utf-8," + Uri.EscapeDataString(string.Join("\r\n",
        "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//FlowOS//EN", "BEGIN:VEVENT",
        $"UID:{SlotId}@flowos",
        $"DTSTAMP:{At(StartUtc)}",
        $"DTSTART:{At(StartUtc)}",
        $"DTEND:{At(EndUtc)}",
        $"SUMMARY:{Escape(Title)}",
        $"LOCATION:{Escape(Place ?? string.Empty)}",
        $"DESCRIPTION:{Escape(Description)}",
        $"URL:{Link}",
        "END:VEVENT", "END:VCALENDAR", string.Empty));

    private static string At(DateTimeOffset moment) => moment.UtcDateTime.ToString(Stamp, CultureInfo.InvariantCulture);

    private static string Escape(string text) =>
        text.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r", string.Empty).Replace("\n", "\\n");
}
