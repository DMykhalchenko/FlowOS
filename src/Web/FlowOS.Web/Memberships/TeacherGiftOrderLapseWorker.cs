// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Memberships.Application.Commands;

namespace FlowOS.Web.Memberships;

// #12603 (D52-X88) — the clock around LapseTeacherGiftOrdersHandler: an order waits seven days whether or not anybody opens it.
internal sealed class TeacherGiftOrderLapseWorker : PeriodicWorker
{
    // Seven days of waiting; an hour's lateness is invisible.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TeacherGiftOrderLapseWorker> _logger;

    public TeacherGiftOrderLapseWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<TeacherGiftOrderLapseWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var lapsed = await scope.ServiceProvider.GetRequiredService<LapseTeacherGiftOrdersHandler>()
            .HandleAsync(new LapseTeacherGiftOrdersCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (lapsed > 0)
            _logger.LogInformation("TeacherGiftOrderLapse: cancelled {Count} unconfirmed order(s) this sweep.", lapsed);
    }
}
