// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Scheduling.Application.Commands;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-S4/K11 (#7427) — a substitution request left Pending past its deadline can no longer be honoured, so a timer moves it to Expired and the class stays with the
// host. A deadline is not an event, so a timer has to notice it. Bounded: one batch per tick, oldest deadline first; idempotent by the aggregate's own Expire. Registered with a
// heartbeat (WorkerHeartbeatCoverageGuardTests): a sweep that stopped ticking would leave requests Pending past their deadline with nothing saying so.
internal sealed class SubstitutionRequestExpirySweeper : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    internal const int BatchSize = 100;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SubstitutionRequestExpirySweeper> _logger;

    public SubstitutionRequestExpirySweeper(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<SubstitutionRequestExpirySweeper> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireDueSubstitutionRequestsHandler>();

        var expired = await expire
            .HandleAsync(new ExpireDueSubstitutionRequestsCommand(BatchSize), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("Expired {Count} substitution request(s) whose deadline had passed.", expired);
    }
}
