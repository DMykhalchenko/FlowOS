// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// #10378 — the clock of the alarm consumer: a thin timer around AlarmConsumerSweeper, in a fresh child scope per tick (a hosted service has no circuit). WHAT to do is the sweeper's decision.
internal sealed class AlarmConsumerService : PeriodicWorker
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AlarmConsumerService> _logger;

    public AlarmConsumerService(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<AlarmConsumerService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var result = await scope.ServiceProvider.GetRequiredService<AlarmConsumerSweeper>().SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (result.Entered > 0 || result.Ended > 0)
            _logger.LogInformation("AlarmConsumer: {Entered} class(es) into an alarm, {Ended} out of it.", result.Entered, result.Ended);
    }
}
