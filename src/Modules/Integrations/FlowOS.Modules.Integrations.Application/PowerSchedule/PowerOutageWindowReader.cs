// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>
/// Answers «which outage windows does this queue have on this day», or nothing. It is information for a quiet line and no more: it
/// raises no event, changes no slot, and asks nothing of the notification path (DEC-266, DEC-409).
/// <para>
/// A window is returned only when (a) the day is TODAY in Europe/Kyiv, (b) the source published a schedule for that date, and
/// (c) the operator's own publication stamp is not older than <see cref="MaxPublicationAge"/> (owner 2026-11-14: 24 hours — a
/// day's schedule is published the evening before, so 16 hours is normal). Anything else — another day, a missing key, a stale
/// stamp, an unknown queue — is an empty answer: a missing line is honest, a wrong one is not.
/// </para>
/// </summary>
public sealed class PowerOutageWindowReader(IPowerScheduleSnapshots snapshots, TimeProvider clock)
{
    public const string TimeZoneId = "Europe/Kyiv";

    public static readonly TimeSpan MaxPublicationAge = TimeSpan.FromHours(24);

    private static readonly IReadOnlyList<PowerOutageWindow> None = [];

    public IReadOnlyList<PowerOutageWindow> WindowsFor(string regionId, string queue, DateOnly classDate)
    {
        var now = clock.GetUtcNow();
        if (classDate != LocalDate(now))
            return None;

        var schedule = snapshots.Get(regionId);
        if (schedule is null || now - schedule.PublishedAt > MaxPublicationAge)
            return None;

        return schedule.Days.TryGetValue(classDate, out var queues) && queues.TryGetValue(queue, out var windows)
            ? windows
            : None;
    }

    public static DateOnly LocalDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime);
}
