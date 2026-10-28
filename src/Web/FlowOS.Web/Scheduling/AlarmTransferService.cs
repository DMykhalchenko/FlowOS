// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// #7347 — the clock of the alarm transfer: a thin timer around AlarmTransferSweeper, in a fresh child scope per tick (a hosted service has no circuit). WHAT to move is
// the sweeper's decision; this class only decides WHEN.
internal sealed class AlarmTransferService : PeriodicWorker
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AlarmTransferService> _logger;

    public AlarmTransferService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<AlarmTransferService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<AlarmTransferSweeper>();
        var moved = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (moved > 0)
            _logger.LogInformation("AlarmTransfer: moved {Count} class(es) this sweep.", moved);
    }
}
