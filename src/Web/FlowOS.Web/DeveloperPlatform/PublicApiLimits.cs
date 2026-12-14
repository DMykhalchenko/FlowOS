// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.DeveloperPlatform;

// Not an AddRateLimiter policy: the pair is known only after the token is read, and UseRateLimiter runs before that.
// In-process, so it is right only while there is one web replica (ADR-0028 §8).
public sealed class PublicApiLimits : IDisposable
{
    private readonly PartitionedRateLimiter<(Guid Tenant, Guid App)> _pairs;
    private readonly PartitionedRateLimiter<string> _addresses;

    public PublicApiLimits(IOptions<PublicApiRateLimitOptions> options)
    {
        var limits = options.Value;
        _pairs = PartitionedRateLimiter.Create<(Guid Tenant, Guid App), (Guid, Guid)>(pair =>
            RateLimitPartition.GetTokenBucketLimiter(pair, _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limits.Burst,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromMinutes(1) / limits.RequestsPerMinute,
                QueueLimit = 0,
            }));
        _addresses = PartitionedRateLimiter.Create<string, string>(address =>
            RateLimitPartition.GetFixedWindowLimiter(address, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = limits.PerAddressPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            }));
    }

    public bool TakeForPair(Guid tenantId, Guid appId)
    {
        using var lease = _pairs.AttemptAcquire((tenantId, appId));
        return lease.IsAcquired;
    }

    // permits 0 only asks whether this address may still try; 1 counts an attempt.
    public bool TakeForAddress(string address, int permits)
    {
        using var lease = _addresses.AttemptAcquire(address, permits);
        return lease.IsAcquired;
    }

    public void Dispose()
    {
        _pairs.Dispose();
        _addresses.Dispose();
    }
}
