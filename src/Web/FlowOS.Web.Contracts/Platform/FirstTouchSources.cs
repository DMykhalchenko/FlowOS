// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Booking.Application.Queries;

namespace FlowOS.Web.Platform;

/// <summary>One row of the «За джерелами» table (D52-V3, #9981): a channel — or <c>null</c> for «Інше» — and its bookings in each of the weeks shown.</summary>
public sealed record FirstTouchSourceRow(AttributionChannel? Channel, IReadOnlyList<int> Weekly)
{
    public int Total => Weekly.Sum();
}

/// <summary>
/// New bookings by the channel of their FIRST touch over the last four weeks, platform-wide (the operator's read, #9981 b). Sums only: no booking, person, tenant or slot is in it. A channel with fewer than
/// <see cref="MinRow"/> bookings in the window is folded into «Інше» (board D52-V3: «лише суми, ряд менше 3 — в «Інше»»), so a row never singles out one or two people. A channel with none is not a row.
/// </summary>
public sealed record FirstTouchSources(IReadOnlyList<DateOnly> Weeks, IReadOnlyList<FirstTouchSourceRow> Rows)
{
    public const int WeekCount = 4;

    public const int MinRow = 3;

    public int Total => Rows.Sum(r => r.Total);

    /// <summary>The window every reader of this uses: four Monday-aligned weeks (UTC), the last one the current, still running. <c>FromUtc</c> is the first Monday at 00:00.</summary>
    public static (DateOnly FirstWeek, DateTimeOffset FromUtc) WindowAt(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var thisMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var firstWeek = thisMonday.AddDays(-7 * (WeekCount - 1));
        return (firstWeek, new DateTimeOffset(firstWeek.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
    }

    /// <summary>Builds the four weeks starting at <paramref name="firstWeek"/> (a Monday) from what the booking read returned.</summary>
    public static FirstTouchSources From(IReadOnlyList<FirstTouchWeek> read, DateOnly firstWeek)
    {
        var weeks = Enumerable.Range(0, WeekCount).Select(i => firstWeek.AddDays(7 * i)).ToList();
        var byWeek = read.ToDictionary(w => w.WeekStart);

        int Count(AttributionChannel channel, DateOnly week) =>
            byWeek.TryGetValue(week, out var w) && w.Bookings.TryGetValue(channel, out var n) ? n : 0;

        var perChannel = Enum.GetValues<AttributionChannel>()
            .Select(channel => new FirstTouchSourceRow(channel, [.. weeks.Select(week => Count(channel, week))]))
            .Where(row => row.Total > 0)
            .ToList();

        var rows = perChannel.Where(r => r.Total >= MinRow).OrderByDescending(r => r.Total).ThenBy(r => r.Channel).ToList();
        var small = perChannel.Where(r => r.Total < MinRow).ToList();
        if (small.Count > 0)
            rows.Add(new FirstTouchSourceRow(null, [.. Enumerable.Range(0, WeekCount).Select(i => small.Sum(r => r.Weekly[i]))]));

        return new FirstTouchSources(weeks, rows);
    }
}
