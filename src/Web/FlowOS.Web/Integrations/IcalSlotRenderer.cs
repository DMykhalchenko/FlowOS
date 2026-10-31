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
    internal static string Render(PublicSlotDetail slot, DateTimeOffset now, string? personalLinkUrl = null)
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
        IcalFeedRenderer.WriteLine(sb, $"LOCATION:{IcalFeedRenderer.Escape(slot.Format == "Online" ? "Online" : slot.StudioName)}");
        var description = slot.InstructorName is null ? slot.StudioName : $"{slot.InstructorName} · {slot.StudioName}";
        IcalFeedRenderer.WriteLine(sb, $"DESCRIPTION:{IcalFeedRenderer.Escape(personalLinkUrl is null ? description : $"{description}\n{personalLinkUrl}")}");
        if (personalLinkUrl is not null)
            IcalFeedRenderer.WriteLine(sb, $"URL:{personalLinkUrl}");
        IcalFeedRenderer.WriteLine(sb, "STATUS:CONFIRMED");
        IcalFeedRenderer.WriteLine(sb, "END:VEVENT");
        IcalFeedRenderer.WriteLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }
}
