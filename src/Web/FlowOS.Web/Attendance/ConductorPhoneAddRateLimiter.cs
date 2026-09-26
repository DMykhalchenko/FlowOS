// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Attendance;

// #6362 — a teacher types a number and a code arrives on that phone, so the send is an SMS a stranger can be
// made to receive. Two bounds, both must admit: per teacher (a teacher adding a room full of latecomers is
// normal; one sending hundreds is not) and per number (one phone should not receive a stream of codes from
// anyone). A partition of its own — not a share of the public booking page's budget (#5063), so neither
// surface can starve the other. Singleton, in-memory: same shape as PublicBookingPhoneStandingRateLimiter.
public sealed class ConductorPhoneAddRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _perActor;
    private readonly PartitionedRateLimiter<string> _perPhone;
    private readonly bool _enabled;

    public ConductorPhoneAddRateLimiter(IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting:ConductorPhoneAdd");
        _enabled = section.GetValue("Enabled", true);
        _perActor = Create(section.GetValue("PerTeacherPermitLimit", 30), TimeSpan.FromMinutes(section.GetValue("PerTeacherWindowMinutes", 60)));
        _perPhone = Create(section.GetValue("PerPhonePermitLimit", 3), TimeSpan.FromMinutes(section.GetValue("PerPhoneWindowMinutes", 10)));
    }

    // The phone's permit is taken only once the teacher's has been granted, so a teacher who is over their
    // own limit does not also spend the number's.
    public bool TryAcquire(PlatformActorId actor, AccountPhoneKey phone)
        => !_enabled
           || (_perActor.AttemptAcquire(actor.Value.ToString("N")).IsAcquired && _perPhone.AttemptAcquire(phone.Value).IsAcquired);

    public void Dispose()
    {
        _perActor.Dispose();
        _perPhone.Dispose();
    }

    private static PartitionedRateLimiter<string> Create(int permitLimit, TimeSpan window)
        => PartitionedRateLimiter.Create<string, string>(key =>
            RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitLimit,
                Window = window,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit = 0,
            }));
}
