// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using System.Globalization;
using System.Text;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Integrations;

// TRC-ICAL-FEED-001 (#4405) — the adapter boundary named by
// docs/architecture/domain/integrations/ical-feed-blueprint.md "Adapter boundary rules": the domain
// query returns full session data (ScheduleSlotDto still carries TenantId/HallId/etc for the caller's
// own use), and THIS is the one place that decides which of those fields cross into the public
// document. A field not read here never reaches a subscriber, however much the DTO carries — student
// names, booking counts, and pricing are never even in scope, because ScheduleSlotDto never carried
// them past GetPublishedSessionsForFeedHandler in the first place.
internal static class IcalFeedRenderer
{
    internal const string DateTimeFormat = "yyyyMMdd'T'HHmmss'Z'";

    internal static string Render(
        string calendarName,
        IReadOnlyList<ScheduleSlotDto> sessions,
        IReadOnlyDictionary<Guid, string> hallNameByHallId)
    {
        var sb = new StringBuilder();
        WriteLine(sb, "BEGIN:VCALENDAR");
        WriteLine(sb, "VERSION:2.0");
        WriteLine(sb, "PRODID:-//FlowOS//FlowOS Calendar Feed//EN");
        WriteLine(sb, "CALSCALE:GREGORIAN");
        WriteLine(sb, "METHOD:PUBLISH");
        WriteLine(sb, $"X-WR-CALNAME:{Escape(calendarName)}");
        WriteLine(sb, "X-WR-TIMEZONE:UTC");
        WriteLine(sb, "X-PUBLISHED-TTL:PT1H");
        WriteLine(sb, "REFRESH-INTERVAL;VALUE=DURATION:PT1H");

        foreach (var session in sessions)
        {
            // #4952 — a venue-less session has no hall; falls back to the same "Online" default a
            // tenant-owned slot with no hall entry uses. #6978 — an online class says so by its format, not
            // by the absence of a hall; the meeting link never enters the public document (DEC-163 rule 4).
            var location = session.Format == nameof(ClassFormat.Online)
                ? "Online"
                : session.HallId is { } hallId
                    ? hallNameByHallId.GetValueOrDefault(hallId, "Online")
                    : "Online";

            WriteLine(sb, "BEGIN:VEVENT");
            WriteLine(sb, $"UID:flowos-{session.Id}@flowos.local");
            WriteLine(sb, $"DTSTART:{session.StartUtc.UtcDateTime.ToString(DateTimeFormat, CultureInfo.InvariantCulture)}");
            WriteLine(sb, $"DTEND:{session.EndUtc.UtcDateTime.ToString(DateTimeFormat, CultureInfo.InvariantCulture)}");
            WriteLine(sb, $"SUMMARY:{Escape(session.Title)}");
            WriteLine(sb, $"LOCATION:{Escape(location)}");
            WriteLine(sb, $"DESCRIPTION:{Escape(session.Description ?? string.Empty)}");
            WriteLine(sb, "STATUS:CONFIRMED");
            WriteLine(sb, $"LAST-MODIFIED:{session.UpdatedAt.UtcDateTime.ToString(DateTimeFormat, CultureInfo.InvariantCulture)}");
            WriteLine(sb, $"SEQUENCE:{session.Sequence}");
            WriteLine(sb, "END:VEVENT");
        }

        WriteLine(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    // RFC 5545 §3.1 line folding: a content line longer than 75 octets is split with a CRLF followed by
    // a single leading space, which readers must strip back out. DESCRIPTION is the only field long
    // enough (up to 2000 chars, schedule.slot_description_too_long) to ever need this in practice.
    internal static void WriteLine(StringBuilder sb, string content)
    {
        var bytes = Encoding.UTF8.GetByteCount(content);
        if (bytes <= 75)
        {
            sb.Append(content).Append("\r\n");
            return;
        }

        var remaining = content;
        var first = true;
        while (remaining.Length > 0)
        {
            var take = Math.Min(remaining.Length, first ? 75 : 74);
            // Never split inside a UTF-8 multi-byte sequence or the fold itself becomes invalid text.
            while (take > 0 && Encoding.UTF8.GetByteCount(remaining[..take]) > (first ? 75 : 74))
                take--;

            sb.Append(first ? "" : " ").Append(remaining[..take]).Append("\r\n");
            remaining = remaining[take..];
            first = false;
        }
    }

    // RFC 5545 §3.3.11: backslash, semicolon, comma and newline are the four characters TEXT must escape.
    internal static string Escape(string value) => value
        .Replace("\\", "\\\\")
        .Replace(";", "\\;")
        .Replace(",", "\\,")
        .Replace("\r\n", "\\n")
        .Replace("\n", "\\n");
}
