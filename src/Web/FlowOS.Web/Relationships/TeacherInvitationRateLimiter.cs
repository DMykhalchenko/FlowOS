// SPDX-License-Identifier: Apache-2.0
using System.Threading.RateLimiting;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Relationships;

// #6663 — a teacher's personal student invitation has two doors and neither had a brake. Issuing mints a
// link for free, so the bound is per TEACHER (a teacher inviting a whole group in an evening is normal;
// hundreds in a day is not). /invite/{token} is anonymous and answers "is this token real, and in what
// state", so its bound is per SOURCE IP: a teacher's partition would mean nothing to a stranger.
//
// Two partitions, two budgets, deliberately not one: a burst of lookups from a shared studio wifi must not
// spend a teacher's issuing allowance, and the reverse. Each teacher/IP is its own partition, so one never
// spends another's. Singleton, in-memory — same shape as ConductorPhoneAddRateLimiter; a restart resets the
// counters, which for a spam brake (not a quota) is the accepted trade.
public sealed class TeacherInvitationRateLimiter : IDisposable
{
    private readonly PartitionedRateLimiter<string> _issuePerTeacher;
    private readonly PartitionedRateLimiter<string> _lookupPerIp;
    private readonly bool _enabled;

    public TeacherInvitationRateLimiter(IConfiguration configuration)
    {
        var section = configuration.GetSection("RateLimiting:TeacherInvitation");
        _enabled = section.GetValue("Enabled", true);
        _issuePerTeacher = Create(
            section.GetValue("IssuePerTeacherPermitLimit", 30),
            TimeSpan.FromHours(section.GetValue("IssuePerTeacherWindowHours", 24)));
        _lookupPerIp = Create(
            section.GetValue("LookupPerIpPermitLimit", 60),
            TimeSpan.FromMinutes(section.GetValue("LookupPerIpWindowMinutes", 10)));
    }

    public bool TryAcquireIssue(PlatformActorId teacher)
        => !_enabled || _issuePerTeacher.AttemptAcquire(teacher.Value.ToString("N")).IsAcquired;

    public bool TryAcquireLookup(string clientIp)
        => !_enabled || _lookupPerIp.AttemptAcquire(clientIp).IsAcquired;

    public void Dispose()
    {
        _issuePerTeacher.Dispose();
        _lookupPerIp.Dispose();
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
