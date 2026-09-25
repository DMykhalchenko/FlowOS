// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Booking;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class PublicBookingPhoneStandingRateLimiterTests
{
    private static PublicBookingPhoneStandingRateLimiter CreateLimiter(int permitLimit, bool enabled = true)
    {
        var settings = new Dictionary<string, string?>
        {
            ["RateLimiting:BookingPhoneStandingLookup:Enabled"] = enabled.ToString(),
            ["RateLimiting:BookingPhoneStandingLookup:PermitLimit"] = permitLimit.ToString(),
            ["RateLimiting:BookingPhoneStandingLookup:WindowMinutes"] = "5",
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new PublicBookingPhoneStandingRateLimiter(configuration);
    }

    // #6246 DoD — the N+1th lookup for the same IP is refused once the permit limit is spent.
    [Fact]
    public void TryAcquire_RefusesTheNPlusOnethLookup_ForTheSameIp()
    {
        using var limiter = CreateLimiter(permitLimit: 2);

        Assert.True(limiter.TryAcquire("203.0.113.5"));
        Assert.True(limiter.TryAcquire("203.0.113.5"));
        Assert.False(limiter.TryAcquire("203.0.113.5"));
    }

    // The whole point of #6246: one counter shared by both the circuit and the door callers, so an
    // enumeration attempt that alternates between the two surfaces still spends the same budget.
    [Fact]
    public void TryAcquire_SharesOneCounter_AcrossBothCallers()
    {
        using var limiter = CreateLimiter(permitLimit: 2);

        Assert.True(limiter.TryAcquire("203.0.113.9")); // simulated circuit call
        Assert.True(limiter.TryAcquire("203.0.113.9")); // simulated door call
        Assert.False(limiter.TryAcquire("203.0.113.9")); // either surface, budget already spent
    }

    [Fact]
    public void TryAcquire_PartitionsByIp_SoOneVisitorNeverSpendsAnothers()
    {
        using var limiter = CreateLimiter(permitLimit: 1);

        Assert.True(limiter.TryAcquire("203.0.113.1"));
        Assert.False(limiter.TryAcquire("203.0.113.1"));
        Assert.True(limiter.TryAcquire("203.0.113.2"));
    }

    [Fact]
    public void TryAcquire_AlwaysSucceeds_WhenDisabled()
    {
        using var limiter = CreateLimiter(permitLimit: 1, enabled: false);

        Assert.True(limiter.TryAcquire("203.0.113.7"));
        Assert.True(limiter.TryAcquire("203.0.113.7"));
        Assert.True(limiter.TryAcquire("203.0.113.7"));
    }
}
