// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;
using FlowOS.BuildingBlocks.Domain.Platform;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.FirstParty;

// The limit of a person is taken after the token is read, because only then is the person known (the built-in limiter runs earlier). In-process, so it is
// right while the host is one replica, as the public API's is.
public sealed class FirstPartyLimits : IDisposable
{
    private readonly PartitionedRateLimiter<Guid> _people;

    public FirstPartyLimits(IOptions<FirstPartyRateLimitOptions> options)
    {
        var limits = options.Value;
        _people = PartitionedRateLimiter.Create<Guid, Guid>(person =>
            RateLimitPartition.GetTokenBucketLimiter(person, _ => new TokenBucketRateLimiterOptions
            {
                TokenLimit = limits.Burst,
                TokensPerPeriod = 1,
                ReplenishmentPeriod = TimeSpan.FromMinutes(1) / limits.RequestsPerMinute,
                QueueLimit = 0,
            }));
    }

    public bool TakeForPerson(PlatformActorId actor)
    {
        using var lease = _people.AttemptAcquire(actor.Value);
        return lease.IsAcquired;
    }

    public void Dispose() => _people.Dispose();
}
