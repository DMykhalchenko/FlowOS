// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #7257 — the reader's own zone, on a surface that knows it and where it may differ from the studio's
/// (the booking widget, framed on a site anyone can open from anywhere). It never replaces
/// <see cref="StudioTime"/>: a surface keeps the studio's clock and uses this only to say that the clock
/// is the studio's and, for a class the reader joins from where they are, what that is on theirs.
/// </summary>
public sealed class VisitorClock
{
    private const int MaxIdLength = 64;

    private readonly TimeZoneInfo _zone;
    private readonly StudioTime _studio;

    private VisitorClock(TimeZoneInfo zone, StudioTime studio)
    {
        _zone = zone;
        _studio = studio;
    }

    /// <summary>
    /// The zone a browser named. A caller's input: an id the server does not know yields null, and the
    /// surface then shows the studio's clock with nothing added.
    /// </summary>
    public static VisitorClock? Parse(string? zoneId, StudioTime studio) =>
        !string.IsNullOrWhiteSpace(zoneId) && zoneId.Length <= MaxIdLength
        && TimeZoneInfo.TryFindSystemTimeZoneById(zoneId, out var zone)
            ? new VisitorClock(zone, studio)
            : null;

    /// <summary>
    /// Whether the two clocks read differently AT THIS INSTANT. Offsets, never zone names: two names can
    /// share a clock, and one name changes its offset across a daylight-saving boundary.
    /// </summary>
    public bool DiffersAt(DateTimeOffset utc) => _zone.GetUtcOffset(utc) != _studio.ToDisplay(utc).Offset;

    public DateTimeOffset ToDisplay(DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, _zone);

    /// <summary>The studio's offset at an instant, as a reader in another zone is told it: «GMT+3».</summary>
    public string StudioOffsetLabel(DateTimeOffset utc) => OffsetLabel(_studio.ToDisplay(utc).Offset);

    public static string OffsetLabel(TimeSpan offset)
    {
        if (offset == TimeSpan.Zero) return "GMT";

        var magnitude = offset.Duration();
        var hours = ((int)magnitude.TotalHours).ToString(CultureInfo.InvariantCulture);
        var minutes = magnitude.Minutes == 0 ? string.Empty : magnitude.Minutes.ToString("':'00", CultureInfo.InvariantCulture);
        return $"GMT{(offset < TimeSpan.Zero ? '-' : '+')}{hours}{minutes}";
    }
}
