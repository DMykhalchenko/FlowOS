// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// #6664 — the clock around ScrubLapsedTeacherStudentInvitationsHandler. A teacher's invitation that lapsed
// unanswered would otherwise keep the invitee's name and contact forever. A background job, not "when
// someone next looks": nobody opens a lapsed invitation.
internal sealed class TeacherInvitationRetentionWorker : PeriodicWorker
{
    // Retention is counted in days, so an hourly sweep is already far finer than the deadline it serves.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TeacherInvitationRetentionWorker> _logger;

    public TeacherInvitationRetentionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<TeacherInvitationRetentionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A throwing sweep must not kill the worker; the work is idempotent, a scrubbed row is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var scrub = scope.ServiceProvider.GetRequiredService<ScrubLapsedTeacherStudentInvitationsHandler>();
        var scrubbed = await scrub
            .HandleAsync(new ScrubLapsedTeacherStudentInvitationsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (scrubbed > 0)
            _logger.LogInformation("TeacherInvitationRetention: scrubbed {Count} lapsed invitation(s) this sweep.", scrubbed);
    }
}
