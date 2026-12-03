// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Integrations;

// #9046 — the one class a student just booked, as a single-event .ics for «Додати в календар». Reads only
// what BookingPage already shows publicly (title, time, studio, teacher): no booking, payment or student
// field exists on PublicSlotDetail, so none can reach the document.
internal static class IcalSlotRenderer
{
    internal static string Render(
        PublicSlotDetail slot, DateTimeOffset now, string? personalLinkUrl = null, string? classLinkUrl = null, StudioNapProfile? nap = null)
    {
        var sb = new StringBuilder();
        IcalFeedRenderer.WriteLine(sb, "BEGIN:VCALENDAR");
        IcalFeedRenderer.WriteLine(sb, "VERSION:2.0");
        IcalFeedRenderer.WriteLine(sb, "PRODID:-//FlowOS//FlowOS Booking//EN");
        IcalFeedRenderer.WriteLine(sb, "CALSCALE:GREGORIAN");
        IcalFeedRenderer.WriteLine(sb, "METHOD:PUBLISH");
        IcalFeedRenderer.WriteLine(sb, "BEGIN:VEVENT");
        IcalFeedRenderer.WriteLine(sb, $"UID:flowos-{slot.Id}@flowos.local");
        IcalFeedRenderer.WriteLine(sb, $"DTSTAMP:{now.UtcDateTime.ToString(IcalFeedRenderer.DateTimeFormat, CultureInfo.InvariantCulture)}");
        IcalFeedRenderer.WriteLine(sb, $"DTSTART:{slot.StartUtc.UtcDateTime.ToString(IcalFeedRenderer.DateTimeFormat, CultureInfo.InvariantCulture)}");
        IcalFeedRenderer.WriteLine(sb, $"DTEND:{slot.EndUtc.UtcDateTime.ToString(IcalFeedRenderer.DateTimeFormat, CultureInfo.InvariantCulture)}");
        IcalFeedRenderer.WriteLine(sb, $"SUMMARY:{IcalFeedRenderer.Escape(slot.Title)}");
        IcalFeedRenderer.WriteLine(sb, $"LOCATION:{IcalFeedRenderer.Escape(StudioDirections.CalendarLocation(slot, nap))}");
        var description = slot.InstructorName is null ? slot.StudioName : $"{slot.InstructorName} · {slot.StudioName}";
        // D52-X53 (#11913): the calendar reminds and opens the class — the link to it is in the description, then the guest's own link.
        var links = new[] { classLinkUrl, personalLinkUrl }.Where(l => l is not null);
        IcalFeedRenderer.WriteLine(sb, $"DESCRIPTION:{IcalFeedRenderer.Escape(string.Join("\n", links.Prepend(description)))}");
        if ((personalLinkUrl ?? classLinkUrl) is { } url)
            IcalFeedRenderer.WriteLine(sb, $"URL:{url}");
        IcalFeedRenderer.WriteLine(sb, "STATUS:CONFIRMED");
        IcalFeedRenderer.WriteLine(sb, "END:VEVENT");
        IcalFeedRenderer.WriteLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }
}
