// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Notifications.ActionItems;

// The clock around WalkInUnmarkedItemSweeper (#7921): a thin timer, a fresh child scope per tick (a hosted service has no circuit). WHAT is opened and for WHOM lives in
// the sweeper; this class only decides WHEN. Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests).
internal sealed class WalkInUnmarkedItemService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WalkInUnmarkedItemService> _logger;

    public WalkInUnmarkedItemService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<WalkInUnmarkedItemService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<WalkInUnmarkedItemSweeper>();
        var opened = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (opened > 0)
            _logger.LogInformation("WalkInUnmarkedItem: opened {Count} item(s) this sweep.", opened);
    }
}
