// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Notifications.Application.Commands;

namespace FlowOS.Web.Notifications.ActionItems;

// The deadline of an ActionItem passes (a freed seat nobody took, a payment nobody made): the item closes as Expired. A
// resolution EVENT closes an item the moment its thing happens; this is the other half, for the thing that never does.
// A deadline is not an event, so a timer has to notice it.
//
// Bounded: one batch per tick, oldest deadline first. If a long outage left more than one batch behind, the next tick takes
// the next — the sweep shortens the backlog, it does not need to empty it in one transaction. It needs no idempotency
// beyond the aggregate's own: Expire does nothing to a closed item.
//
// Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests): a sweep that stops ticking would leave open items
// showing past their deadline in «Потребує дії» with nothing saying so.
internal sealed class ActionItemExpiryWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    internal const int BatchSize = 200;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _time;
    private readonly ILogger<ActionItemExpiryWorker> _logger;

    public ActionItemExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider time,
        ILogger<ActionItemExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _time = time;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireDueActionItemsHandler>();

        var expired = await expire
            .HandleAsync(new ExpireDueActionItemsCommand(_time.GetUtcNow(), BatchSize), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("Expired {Count} action item(s) whose deadline had passed.", expired);
    }
}
