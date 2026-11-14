// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.Modules.Integrations.Application.PowerSchedule;

namespace FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;

/// <summary>
/// Reads one <c>outage-data-ua</c> region file (<c>meta.schemaVersion</c> 1.0.0). Returns <see langword="null"/> for a file it cannot
/// understand — a changed schema, a missing key, an unparsable stamp — so a drifted source gives no line instead of a wrong one.
/// <para>
/// Cell values: <c>yes</c> light; <c>no</c> the whole hour off; <c>first</c> / <c>second</c> the first / second half hour off;
/// <c>maybe</c>, <c>mfirst</c>, <c>msecond</c> a POSSIBLE outage — not a scheduled one, so not a window. Any other value makes that queue
/// unreadable for the day and it is left out of it.
/// </para>
/// </summary>
public static class OutageDataUaParser
{
    public const string SupportedSchemaVersion = "1.0.0";

    private const int HalfHour = 30;
    private const int HoursInDay = 24;

    public static PowerRegionSchedule? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (!root.TryGetProperty("meta", out var meta)
                || !meta.TryGetProperty("schemaVersion", out var version)
                || version.GetString() != SupportedSchemaVersion
                || !root.TryGetProperty("regionId", out var regionId)
                || regionId.GetString() is not { Length: > 0 } region
                || !root.TryGetProperty("fact", out var fact)
                || !fact.TryGetProperty("update", out var update)
                || !TryParsePublishedAt(update.GetString(), out var publishedAt)
                || !fact.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var days = new Dictionary<DateOnly, IReadOnlyDictionary<string, IReadOnlyList<PowerOutageWindow>>>();
            var queueKeys = new SortedSet<string>(StringComparer.Ordinal);

            foreach (var day in data.EnumerateObject())
            {
                if (!long.TryParse(day.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var epoch))
                    return null;

                var date = PowerOutageWindowReader.LocalDate(DateTimeOffset.FromUnixTimeSeconds(epoch));
                var queues = new Dictionary<string, IReadOnlyList<PowerOutageWindow>>(StringComparer.Ordinal);

                foreach (var queue in day.Value.EnumerateObject())
                {
                    queueKeys.Add(queue.Name);
                    if (TryReadQueue(queue.Value, out var windows))
                        queues[queue.Name] = windows;
                }

                days[date] = queues;
            }

            return new PowerRegionSchedule(region, publishedAt, days, [.. queueKeys]);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static bool TryParsePublishedAt(string? stamp, out DateTimeOffset publishedAt)
    {
        publishedAt = default;
        if (!DateTime.TryParseExact(stamp, "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
            return false;

        var zone = TimeZoneInfo.FindSystemTimeZoneById(PowerOutageWindowReader.TimeZoneId);
        publishedAt = new DateTimeOffset(local, zone.GetUtcOffset(local));
        return true;
    }

    private static bool TryReadQueue(JsonElement hours, out IReadOnlyList<PowerOutageWindow> windows)
    {
        windows = [];
        var off = new bool[HoursInDay * 2];

        for (var hour = 1; hour <= HoursInDay; hour++)
        {
            if (!hours.TryGetProperty(hour.ToString(CultureInfo.InvariantCulture), out var cell) || cell.GetString() is not { } value)
                return false;

            var slot = (hour - 1) * 2;
            switch (value)
            {
                case "yes":
                case "maybe":
                case "mfirst":
                case "msecond":
                    break;
                case "no":
                    off[slot] = off[slot + 1] = true;
                    break;
                case "first":
                    off[slot] = true;
                    break;
                case "second":
                    off[slot + 1] = true;
                    break;
                default:
                    return false;
            }
        }

        windows = Merge(off);
        return true;
    }

    private static List<PowerOutageWindow> Merge(bool[] off)
    {
        var result = new List<PowerOutageWindow>();
        var start = -1;

        for (var slot = 0; slot <= off.Length; slot++)
        {
            var isOff = slot < off.Length && off[slot];
            if (isOff && start < 0)
                start = slot;
            else if (!isOff && start >= 0)
            {
                result.Add(new PowerOutageWindow(start * HalfHour, slot * HalfHour));
                start = -1;
            }
        }

        return result;
    }
}
