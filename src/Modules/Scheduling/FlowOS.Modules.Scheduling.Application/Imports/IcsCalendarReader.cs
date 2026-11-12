// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;

namespace FlowOS.Modules.Scheduling.Application.Imports;

// Google v2 G1 (#10255) — a deliberately small RFC 5545 reader: exactly what a Google Calendar (or Apple / Outlook) export carries for a class.
// Line unfolding, TEXT unescaping, VEVENT blocks, and DTSTART / DTEND / DURATION / RRULE / EXDATE / RECURRENCE-ID / STATUS. Everything else
// (alarms, attendees, VTIMEZONE bodies) is ignored; a TZID is resolved by name later, not from the VTIMEZONE block.
public static class IcsCalendarReader
{
    public static bool LooksLikeCalendar(string text) =>
        text.Contains("BEGIN:VCALENDAR", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<IcsEvent> Read(string text)
    {
        var events = new List<IcsEvent>();
        var lines = Unfold(text);

        var inEvent = false;
        var depth = 0;
        var props = new List<(string Name, Dictionary<string, string> Params, string Value)>();

        foreach (var line in lines)
        {
            if (line.Equals("BEGIN:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                inEvent = true;
                depth = 0;
                props = [];
                continue;
            }

            if (!inEvent)
                continue;

            if (line.Equals("END:VEVENT", StringComparison.OrdinalIgnoreCase))
            {
                events.Add(Build(props));
                inEvent = false;
                continue;
            }

            // A nested component (VALARM) is skipped as a whole so its own DESCRIPTION / TRIGGER never overwrite the event's.
            if (line.StartsWith("BEGIN:", StringComparison.OrdinalIgnoreCase)) { depth++; continue; }
            if (line.StartsWith("END:", StringComparison.OrdinalIgnoreCase)) { depth--; continue; }
            if (depth > 0)
                continue;

            var parsed = ParseLine(line);
            if (parsed is not null)
                props.Add(parsed.Value);
        }

        return events;
    }

    private static IcsEvent Build(List<(string Name, Dictionary<string, string> Params, string Value)> props)
    {
        string Text(string name) => props.Where(p => p.Name == name).Select(p => Unescape(p.Value)).FirstOrDefault() ?? string.Empty;
        string? TextOrNull(string name) => props.Where(p => p.Name == name).Select(p => Unescape(p.Value)).FirstOrDefault() is { Length: > 0 } v ? v : null;

        IcsTime? Time(string name) =>
            props.Where(p => p.Name == name).Select(p => ParseTime(p.Params, p.Value)).FirstOrDefault();

        var duration = props.Where(p => p.Name == "DURATION").Select(p => ParseDuration(p.Value)).FirstOrDefault();

        var excluded = new List<IcsTime>();
        foreach (var p in props.Where(p => p.Name == "EXDATE"))
            foreach (var part in p.Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                if (ParseTime(p.Params, part) is { } t)
                    excluded.Add(t);

        return new IcsEvent(
            Uid: Text("UID"),
            Summary: Text("SUMMARY").Trim(),
            Description: TextOrNull("DESCRIPTION"),
            Location: TextOrNull("LOCATION"),
            Start: Time("DTSTART"),
            End: Time("DTEND"),
            Duration: duration,
            RecurrenceRule: props.Where(p => p.Name == "RRULE").Select(p => p.Value).FirstOrDefault(),
            ExcludedDates: excluded,
            RecurrenceId: Time("RECURRENCE-ID"),
            IsCancelled: string.Equals(props.Where(p => p.Name == "STATUS").Select(p => p.Value).FirstOrDefault()?.Trim(), "CANCELLED", StringComparison.OrdinalIgnoreCase));
    }

    // RFC 5545 §3.1 — a long line is folded as CRLF + one space or tab; unfolding joins it back.
    private static List<string> Unfold(string text)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t'))
            {
                sb.Append(raw, 1, raw.Length - 1);
                continue;
            }

            if (sb.Length > 0)
                result.Add(sb.ToString());
            sb.Clear();
            sb.Append(raw);
        }

        if (sb.Length > 0)
            result.Add(sb.ToString());

        return result;
    }

    private static (string Name, Dictionary<string, string> Params, string Value)? ParseLine(string line)
    {
        var colon = IndexOfValueColon(line);
        if (colon <= 0)
            return null;

        var head = line[..colon].Split(';');
        var name = head[0].Trim().ToUpperInvariant();
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in head.Skip(1))
        {
            var eq = part.IndexOf('=', StringComparison.Ordinal);
            if (eq > 0)
                parameters[part[..eq].Trim()] = part[(eq + 1)..].Trim().Trim('"');
        }

        return (name, parameters, line[(colon + 1)..]);
    }

    // The first colon outside double quotes separates the name+params from the value (a quoted param value may contain one).
    private static int IndexOfValueColon(string line)
    {
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"') quoted = !quoted;
            else if (line[i] == ':' && !quoted) return i;
        }

        return -1;
    }

    private static string Unescape(string value) =>
        value.Replace("\\n", "\n", StringComparison.OrdinalIgnoreCase)
            .Replace("\\,", ",", StringComparison.Ordinal)
            .Replace("\\;", ";", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);

    internal static IcsTime? ParseTime(Dictionary<string, string> parameters, string value)
    {
        value = value.Trim();
        var isDate = parameters.TryGetValue("VALUE", out var kind) && kind.Equals("DATE", StringComparison.OrdinalIgnoreCase);

        if (isDate || value.Length == 8)
            return DateTime.TryParseExact(value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                ? new IcsTime(d, null, false, true)
                : null;

        var utc = value.EndsWith('Z');
        var core = utc ? value[..^1] : value;
        if (!DateTime.TryParseExact(core, "yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
            return null;

        parameters.TryGetValue("TZID", out var tz);
        return new IcsTime(dt, utc ? null : tz, utc, false);
    }

    // PT1H, PT1H30M, P1D, P1W — enough for a class length.
    private static TimeSpan? ParseDuration(string value)
    {
        value = value.Trim();
        if (value.Length < 2 || value[0] != 'P')
            return null;

        var total = TimeSpan.Zero;
        var inTime = false;
        var number = new StringBuilder();
        foreach (var ch in value[1..])
        {
            if (ch == 'T') { inTime = true; continue; }
            if (char.IsDigit(ch)) { number.Append(ch); continue; }
            if (number.Length == 0 || !int.TryParse(number.ToString(), out var n))
                return null;

            number.Clear();
            total += (ch, inTime) switch
            {
                ('W', false) => TimeSpan.FromDays(7 * n),
                ('D', false) => TimeSpan.FromDays(n),
                ('H', true) => TimeSpan.FromHours(n),
                ('M', true) => TimeSpan.FromMinutes(n),
                ('S', true) => TimeSpan.FromSeconds(n),
                _ => TimeSpan.MinValue,
            };
            if (total == TimeSpan.MinValue)
                return null;
        }

        return total;
    }
}
