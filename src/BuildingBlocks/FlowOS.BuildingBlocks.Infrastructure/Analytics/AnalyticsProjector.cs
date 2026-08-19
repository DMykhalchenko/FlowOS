// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// Turns flowos.outbox_messages into the rollup tables Grafana and (later) the tenant statistics screen
// read (#4149). Separated from the BackgroundService that ticks it for the same reason OutboxDrainer
// is: a worker only observable by waiting for a timer is a worker nobody actually tests.
//
// Deliberately NOT an IOutboxEventHandler — see AGENTS.md and #4149. This keeps its OWN cursor over
// Sequence, and advancing that cursor happens in the SAME SaveChanges as the rollup rows it produced,
// which is what makes a rebuild exact: reset the cursor to zero, delete the rollups, run again, and the
// numbers must come back identical, because the projection is a pure function of (log contents, cursor
// position) and nothing else.
public sealed class AnalyticsProjector
{
    private readonly AnalyticsDbContext _db;
    private readonly IReadOnlyList<IAnalyticsDimensionExtractor> _extractors;
    private readonly TimeProvider _clock;
    private readonly ILogger<AnalyticsProjector> _logger;

    public AnalyticsProjector(
        AnalyticsDbContext db,
        IEnumerable<IAnalyticsDimensionExtractor> extractors,
        TimeProvider clock,
        ILogger<AnalyticsProjector> logger)
    {
        _db = db;
        _extractors = extractors.ToArray();
        _clock = clock;
        _logger = logger;
    }

    public async Task<int> ProjectAsync(int batchSize, CancellationToken cancellationToken)
    {
        var cursor = await _db.Cursors.SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (cursor is null)
        {
            cursor = AnalyticsCursor.AtZero();
            _db.Cursors.Add(cursor);
        }

        var batch = await _db.Messages
            .Where(m => m.Sequence > cursor.LastProcessedSequence)
            .OrderBy(m => m.Sequence)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        if (batch.Count == 0)
        {
            return 0;
        }

        foreach (var message in batch)
        {
            await ApplyEventRollupAsync(message, cancellationToken).ConfigureAwait(false);
            await ApplyFunnelDimensionsAsync(message, cancellationToken).ConfigureAwait(false);
        }

        cursor.AdvanceTo(batch[^1].Sequence, _clock.GetUtcNow());
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return batch.Count;
    }

    // Every event type, unconditionally — this is the rollup that makes the design cover the ~106
    // event types raised against the handful with an IOutboxEventHandler (#4149).
    private async Task ApplyEventRollupAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var bucket = AnalyticsTimeBucket.Hourly(message.OccurredAtUtc);

        var rollup = FindTracked(message.TenantId, message.EventType, bucket)
            ?? await _db.EventRollups.SingleOrDefaultAsync(
                r => r.TenantId == message.TenantId && r.EventType == message.EventType && r.BucketStartUtc == bucket,
                cancellationToken).ConfigureAwait(false);

        if (rollup is null)
        {
            _db.EventRollups.Add(EventRollup.Create(message.TenantId, message.EventType, bucket, 1));
        }
        else
        {
            rollup.Add(1);
        }
    }

    // Additive on top of the generic rollup above: recognized events also land a (provider, outcome)
    // fact. An extractor that cannot make sense of a row — unknown event type, or (for a future
    // payload-reading extractor) malformed JSON — must never stop the generic count or the cursor: the
    // row is still processed, only the funnel-specific dimension is missing for it.
    private async Task ApplyFunnelDimensionsAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        foreach (var extractor in _extractors)
        {
            string provider;
            string outcome;
            bool matched;

            try
            {
                matched = extractor.TryExtract(message, out provider, out outcome);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Analytics dimension extraction failed for {EventType} (sequence {Sequence}); row still counted generically.",
                    message.EventType,
                    message.Sequence);
                continue;
            }

            if (!matched)
            {
                continue;
            }

            await UpsertFunnelRollupAsync(message.TenantId, provider, outcome, message.OccurredAtUtc, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    private async Task UpsertFunnelRollupAsync(
        TenantId? tenantId, string provider, string outcome, DateTimeOffset occurredAtUtc, CancellationToken cancellationToken)
    {
        var bucket = AnalyticsTimeBucket.Hourly(occurredAtUtc);

        var rollup = FindTracked(tenantId, provider, outcome, bucket)
            ?? await _db.PaymentFunnelRollups.SingleOrDefaultAsync(
                r => r.TenantId == tenantId && r.Provider == provider && r.Outcome == outcome && r.BucketStartUtc == bucket,
                cancellationToken).ConfigureAwait(false);

        if (rollup is null)
        {
            _db.PaymentFunnelRollups.Add(PaymentFunnelRollup.Create(tenantId, provider, outcome, bucket, 1));
        }
        else
        {
            rollup.Add(1);
        }
    }

    // A batch can contain two events with the same rollup key, and EF's LINQ query above hits the
    // DATABASE, not entities added earlier in this same unsaved context — so the second occurrence
    // must be found here, in the ChangeTracker, or it creates a duplicate row instead of incrementing.
    private EventRollup? FindTracked(TenantId? tenantId, string eventType, DateTimeOffset bucket) =>
        _db.ChangeTracker.Entries<EventRollup>()
            .Select(e => e.Entity)
            .FirstOrDefault(r => r.TenantId == tenantId && r.EventType == eventType && r.BucketStartUtc == bucket);

    private PaymentFunnelRollup? FindTracked(TenantId? tenantId, string provider, string outcome, DateTimeOffset bucket) =>
        _db.ChangeTracker.Entries<PaymentFunnelRollup>()
            .Select(e => e.Entity)
            .FirstOrDefault(r => r.TenantId == tenantId && r.Provider == provider && r.Outcome == outcome && r.BucketStartUtc == bucket);
}
