// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// (tenant, event type, hour bucket) -> count, rebuilt from flowos.outbox_messages rather than counted
// as events arrive — see AnalyticsProjector. Covers EVERY event type raised, not only the ones with an
// IOutboxEventHandler (#4149).
//
// TenantId is nullable and that is meaningful, not missing data: OutboxMessage.TenantId is null for
// platform-owned aggregates (no tenant exists to blame the row on), and a rollup must preserve that as
// platform scope rather than folding it into an "unknown tenant" bucket.
public sealed class EventRollup
{
    public Guid Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public string EventType { get; private set; } = string.Empty;
    public DateTimeOffset BucketStartUtc { get; private set; }
    public long Count { get; private set; }

    private EventRollup() { }

    public static EventRollup Create(TenantId? tenantId, string eventType, DateTimeOffset bucketStartUtc, long count) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            EventType = eventType,
            BucketStartUtc = bucketStartUtc,
            Count = count,
        };

    public void Add(long delta) => Count += delta;
}
