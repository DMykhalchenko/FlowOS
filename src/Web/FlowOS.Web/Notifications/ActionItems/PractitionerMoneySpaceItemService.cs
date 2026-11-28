// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Notifications.ActionItems;

// The clock around PractitionerMoneySpaceItemSweeper (#11704): a thin timer, a fresh child scope per tick (a hosted service has no circuit). WHAT is removed lives in the sweeper; this class only
// decides WHEN: at start, which is when the rows of before #11710 go, and then once a day — the sweep reads a space's whole history of money rows, one order each. Registered with a heartbeat
// (WorkerHeartbeatCoverageGuardTests).
internal sealed class PractitionerMoneySpaceItemService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PractitionerMoneySpaceItemService> _logger;

    public PractitionerMoneySpaceItemService(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<PractitionerMoneySpaceItemService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<PractitionerMoneySpaceItemSweeper>();
        var removed = await sweeper.SweepAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("PractitionerMoneySpaceItems: removed {Count} row(s) of a space about a practitioner's money.", removed);
    }
}
