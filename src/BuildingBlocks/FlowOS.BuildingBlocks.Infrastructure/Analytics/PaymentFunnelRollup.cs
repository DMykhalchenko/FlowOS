// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Infrastructure.Analytics;

// (tenant, provider, outcome, hour bucket) -> count. The funnel dimensions a bare event type cannot
// carry (which provider, what happened) — see IAnalyticsDimensionExtractor. Same platform-scope rule
// on TenantId as EventRollup: null means platform scope, never unknown.
public sealed class PaymentFunnelRollup
{
    public Guid Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public DateTimeOffset BucketStartUtc { get; private set; }
    public long Count { get; private set; }

    private PaymentFunnelRollup() { }

    public static PaymentFunnelRollup Create(
        TenantId? tenantId, string provider, string outcome, DateTimeOffset bucketStartUtc, long count) =>
        new()
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            Provider = provider,
            Outcome = outcome,
            BucketStartUtc = bucketStartUtc,
            Count = count,
        };

    public void Add(long delta) => Count += delta;
}
