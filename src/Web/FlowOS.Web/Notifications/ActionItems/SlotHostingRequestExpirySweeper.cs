// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Scheduling.Application.Commands;

namespace FlowOS.Web.Notifications.ActionItems;

// DEC-255 D21-K11 (#7422) — a hosting request left Pending past the class start can no longer be confirmed
// (SlotHostingRequest.Confirm refuses a past start), so a timer moves it to Expired and tells the teacher. A
// deadline is not an event, so a timer has to notice it — the same shape as ActionItemExpiryWorker, which
// independently closes the studio's own ActionItem once its deadline lapses.
//
// Bounded: one batch per tick, oldest deadline first; a backlog shortens over ticks rather than draining in one
// transaction. Idempotent by the aggregate's own Expire (it does nothing to a request that is not Pending).
// Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests): a sweep that stopped ticking would leave
// requests Pending past their class start with nothing saying so.
internal sealed class SlotHostingRequestExpirySweeper : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    internal const int BatchSize = 100;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SlotHostingRequestExpirySweeper> _logger;

    public SlotHostingRequestExpirySweeper(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<SlotHostingRequestExpirySweeper> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireDueSlotHostingRequestsHandler>();

        var expired = await expire
            .HandleAsync(new ExpireDueSlotHostingRequestsCommand(BatchSize), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("Expired {Count} slot hosting request(s) whose deadline had passed.", expired);
    }
}
