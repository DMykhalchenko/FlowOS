// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Analytics;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

/// <summary>#5990's windowed read of the two rollup tables — the first reader either has ever had.</summary>
public sealed class PlatformMetricsAnalyticsReader : IPlatformMetricsAnalyticsReader
{
    private static readonly string[] FunnelOutcomes = ["Created", "Completed", "Failed", "Expired"];

    private readonly AnalyticsDbContext _db;

    public PlatformMetricsAnalyticsReader(AnalyticsDbContext db) => _db = db;

    public async Task<PlatformMetricsAnalyticsReading> ReadAsync(
        DateTimeOffset sinceUtc, DateTimeOffset untilUtc, string signupEventType, CancellationToken cancellationToken)
    {
        var cursor = await _db.Cursors.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == AnalyticsCursor.SingletonId, cancellationToken)
            .ConfigureAwait(false);

        // The bucket is HOURLY (AnalyticsTimeBucket.Hourly), so a bucket starting inside [since, until)
        // is the correct inclusion test — a bucket the window only partially overlaps at its edges would
        // need sub-hour precision this page does not claim.
        var signups = await _db.EventRollups.AsNoTracking()
            .Where(r => r.EventType == signupEventType && r.BucketStartUtc >= sinceUtc && r.BucketStartUtc < untilUtc)
            .SumAsync(r => (long?)r.Count, cancellationToken).ConfigureAwait(false) ?? 0;

        // Aggregate across every Provider and every tenant — #5990's DoD is aggregates only, and a
        // per-provider breakdown is out of scope for this slice (spec → "Four independent sections").
        var funnel = await _db.PaymentFunnelRollups.AsNoTracking()
            .Where(r => FunnelOutcomes.Contains(r.Outcome) && r.BucketStartUtc >= sinceUtc && r.BucketStartUtc < untilUtc)
            .GroupBy(r => r.Outcome)
            .Select(g => new { Outcome = g.Key, Count = g.Sum(r => r.Count) })
            .ToDictionaryAsync(x => x.Outcome, x => x.Count, cancellationToken)
            .ConfigureAwait(false);

        return new PlatformMetricsAnalyticsReading(
            signups,
            funnel.GetValueOrDefault("Created"),
            funnel.GetValueOrDefault("Completed"),
            funnel.GetValueOrDefault("Failed"),
            funnel.GetValueOrDefault("Expired"),
            cursor?.UpdatedAtUtc);
    }

    public async Task<TenantEventCounts> ReadByTenantAsync(
        DateTimeOffset sinceUtc, DateTimeOffset untilUtc, string eventType, CancellationToken cancellationToken)
    {
        var cursor = await _db.Cursors.AsNoTracking()
            .SingleOrDefaultAsync(c => c.Id == AnalyticsCursor.SingletonId, cancellationToken)
            .ConfigureAwait(false);

        var rows = await _db.EventRollups.AsNoTracking()
            .Where(r => r.EventType == eventType && r.TenantId != null && r.BucketStartUtc >= sinceUtc && r.BucketStartUtc < untilUtc)
            .GroupBy(r => r.TenantId!)
            .Select(g => new { Tenant = g.Key, Count = g.Sum(r => r.Count) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        return new TenantEventCounts(rows.ToDictionary(r => r.Tenant!.Value.Value, r => r.Count), cursor?.UpdatedAtUtc);
    }
}
