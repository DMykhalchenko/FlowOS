// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// A per-person quiet-hours window (#2861): a local-time-of-day span [Start, End) in a named IANA timezone,
// during which Normal/Low notifications are deferred (never Critical). Timezone handling mirrors the
// repo-wide idiom — a validated IANA id string + BCL TimeZoneInfo (no NodaTime), same as Tenant.TimeZoneId.
public readonly record struct QuietHoursWindow
{
    public TimeOnly Start { get; }
    public TimeOnly End { get; }
    public string TimeZoneId { get; }

    private QuietHoursWindow(TimeOnly start, TimeOnly end, string timeZoneId)
    {
        Start = start;
        End = end;
        TimeZoneId = timeZoneId;
    }

    public static QuietHoursWindow Create(TimeOnly start, TimeOnly end, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId) || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            throw new InvalidOperationException("notification.quiet_hours_invalid_timezone");
        if (start == end)
            throw new InvalidOperationException("notification.quiet_hours_empty_window");
        return new QuietHoursWindow(start, end, timeZoneId);
    }

    // Is the given UTC instant inside the window, evaluated in the window's own timezone? A window whose
    // End is not after its Start crosses midnight (e.g. 22:00–07:00) and is handled explicitly.
    public bool Contains(DateTimeOffset instantUtc)
    {
        var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(instantUtc, Zone()).DateTime);
        return Start <= End
            ? local >= Start && local < End
            : local >= Start || local < End;
    }

    // The UTC instant at which the window currently containing `instantUtc` ends — i.e. when a notification
    // deferred now should be released. Caller ensures Contains(instantUtc) is true.
    public DateTimeOffset EndsAtUtc(DateTimeOffset instantUtc)
    {
        var zone = Zone();
        var local = TimeZoneInfo.ConvertTime(instantUtc, zone);
        var localDate = DateOnly.FromDateTime(local.DateTime);
        var localTime = TimeOnly.FromDateTime(local.DateTime);

        // Same-day window ends later today; a midnight-crossing window ends today if we are in its
        // early-morning tail (local < End), else after midnight tomorrow.
        var endDate = Start <= End || localTime < End ? localDate : localDate.AddDays(1);
        var localEnd = endDate.ToDateTime(End);
        return new DateTimeOffset(localEnd, zone.GetUtcOffset(localEnd)).ToUniversalTime();
    }

    // The UTC instant at which the window that contains `instantUtc` began (#10483) — the mirror of EndsAtUtc, for a reminder that has to go out before the window
    // starts. Caller ensures Contains(instantUtc) is true.
    public DateTimeOffset StartsAtUtc(DateTimeOffset instantUtc)
    {
        var zone = Zone();
        var local = TimeZoneInfo.ConvertTime(instantUtc, zone);
        var localDate = DateOnly.FromDateTime(local.DateTime);
        var localTime = TimeOnly.FromDateTime(local.DateTime);

        // A same-day window began today; a midnight-crossing one began today when we are before midnight (local >= Start) and yesterday in its early-morning tail.
        var startDate = Start <= End || localTime >= Start ? localDate : localDate.AddDays(-1);
        var localStart = startDate.ToDateTime(Start);
        return new DateTimeOffset(localStart, zone.GetUtcOffset(localStart)).ToUniversalTime();
    }

    private TimeZoneInfo Zone() => TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
}
