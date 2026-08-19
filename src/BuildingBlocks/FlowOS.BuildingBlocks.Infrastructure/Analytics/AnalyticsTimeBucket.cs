// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// Hour granularity: coarse enough that a rebuild over the whole log stays a handful of rows per
// (tenant, event type), fine enough for a funnel chart. Not configurable per event type today — every
// rollup shares one bucket size, which is also what keeps a rebuild's identical-numbers property simple
// to state and to test.
public static class AnalyticsTimeBucket
{
    public static DateTimeOffset Hourly(DateTimeOffset occurredAtUtc)
    {
        var utc = occurredAtUtc.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }
}
