// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;

namespace FlowOS.Web.Booking;

/// <summary>
/// #6246 (flowos-ops#2085) — the per-IP budget for <see cref="PublicBookingPhoneStandingLookup"/>, shared
/// across BOTH callers: <c>BookingPage.SubmitGuestPhoneAsync</c>'s circuit event and
/// <c>PublicBookingGuestRegisterEndpoints.HandleRegister</c>'s door. A probe that stays under either
/// surface's own request-level limit still spends THIS counter, so routing an enumeration attempt through
/// the cheaper of the two surfaces buys no extra budget — the opposite of the #5063 split this file's
/// sibling policies otherwise follow, because both callers ask the identical standing question about the
/// same phone number rather than performing two different-cost operations.
/// </summary>
/// <remarks>
/// Built directly on <see cref="PartitionedRateLimiter{TResource}"/> rather than <c>AddRateLimiter</c>'s
/// policy pipeline, because the circuit caller has no <c>HttpContext</c>/endpoint to attach a policy to —
/// the same constraint ADR-0014 names for <c>DbContext</c> access from a Blazor Server circuit.
/// </remarks>
public sealed class PublicBookingPhoneStandingRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter;
    private readonly bool _enabled;

    public PublicBookingPhoneStandingRateLimiter(IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting:BookingPhoneStandingLookup");
        _enabled = section.GetValue("Enabled", true);
        var permitLimit = section.GetValue("PermitLimit", 10);
        var windowMinutes = section.GetValue("WindowMinutes", 5);

        _limiter = PartitionedRateLimiter.Create<string, string>(ip =>
            RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = TimeSpan.FromMinutes(windowMinutes),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            }));
    }

    public bool TryAcquire(string clientIp) => !_enabled || _limiter.AttemptAcquire(clientIp).IsAcquired;

    public void Dispose() => _limiter.Dispose();
}
