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

    /// <summary>The queues a region publishes, for the premises setting to offer; empty when the region has no snapshot (no data → no field).</summary>
    public IReadOnlyList<string> QueuesFor(string regionId) =>
        snapshots.Get(regionId)?.Queues.OrderBy(q => q, QueueOrder.Instance).ToList() ?? [];

    /// <summary>
    /// The windows of the queue that overlap a class — what the class's own sheet may say. The class must be on today's date (see <see cref="WindowsFor"/>);
    /// a window that ends before the class starts or begins after it ends is not the class's concern.
    /// </summary>
    public IReadOnlyList<PowerOutageWindow> WindowsDuring(string regionId, string queue, DateTimeOffset startUtc, DateTimeOffset endUtc)
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);
        var start = TimeZoneInfo.ConvertTime(startUtc, zone);
        var end = TimeZoneInfo.ConvertTime(endUtc, zone);
        var date = DateOnly.FromDateTime(start.DateTime);
        var startMinute = start.Hour * 60 + start.Minute;
        var endMinute = DateOnly.FromDateTime(end.DateTime) == date ? end.Hour * 60 + end.Minute : 24 * 60;

        return [.. WindowsFor(regionId, queue, date).Where(w => w.StartMinute < endMinute && w.EndMinute > startMinute)];
    }

    public static DateOnly LocalDate(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId)).DateTime);

    // «GPV2.1» before «GPV10.1»: the keys are numbers in the source, and a text order would put 10 before 2.
    private sealed class QueueOrder : IComparer<string>
    {
        public static readonly QueueOrder Instance = new();

        public int Compare(string? x, string? y) => Key(x).CompareTo(Key(y));

        private static (int Group, int Sub, string Raw) Key(string? queue)
        {
            var label = PowerScheduleRegions.QueueLabel(queue ?? string.Empty);
            var parts = label.Split('.');
            return int.TryParse(parts[0], out var group) && (parts.Length < 2 || int.TryParse(parts[1], out _))
                ? (group, parts.Length > 1 ? int.Parse(parts[1]) : 0, label)
                : (int.MaxValue, 0, label);
        }
    }
}
