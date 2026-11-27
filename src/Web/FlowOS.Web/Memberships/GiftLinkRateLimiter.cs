// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;

namespace FlowOS.Web.Memberships;

// #11551 — /gift/{Code} is anonymous and answers «is this code a gift, and in what state», so it is braked per source address, as /invite/{token} is (#6663). The code is 128 random bits: this is a
// brake on noise, not what makes guessing hopeless. The window is the one the board GiftRedeemTooMany names («за 15 хвилин»). Singleton, in memory: a restart resets the counters.
public sealed class GiftLinkRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _perIp;
    private readonly bool _enabled;

    public GiftLinkRateLimiter(IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting:GiftLink");
        _enabled = section.GetValue("Enabled", true);
        var permits = section.GetValue("LookupPerIpPermitLimit", 60);
        var window = TimeSpan.FromMinutes(section.GetValue("LookupPerIpWindowMinutes", 15));
        _perIp = PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permits,
                Window = window,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            }));
    }

    public bool TryAcquireLookup(string clientIp)
        => !_enabled || _perIp.AttemptAcquire(clientIp).IsAcquired;

    public void Dispose() => _perIp.Dispose();
}
