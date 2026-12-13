// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Scheduling;

// The clock around LowAttendanceWarningSweeper (#7677): a thin timer, a fresh child scope per tick. Every five minutes is enough: the warning is six hours before the start and goes once per class.
// Registered with a heartbeat (WorkerHeartbeatCoverageGuardTests).
internal sealed class LowAttendanceWarningService : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LowAttendanceWarningService> _logger;

    public LowAttendanceWarningService(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<LowAttendanceWarningService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sweeper = scope.ServiceProvider.GetRequiredService<LowAttendanceWarningSweeper>();
        var warned = await sweeper.SweepAsync(_timeProvider.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (warned > 0)
            _logger.LogInformation("LowAttendance: warned {Count} class(es) this sweep.", warned);
    }
}
