// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Leasing.Application.Commands;

namespace FlowOS.Web.Leasing;

// «Шукаю» kind 3 (#12320) — the clock around ExpireHallSeekRequestsHandler. A teacher's request that nobody withdrew would stay Open
// forever: it keeps the teacher's one active request taken and keeps showing to hosts. A background job, for the reason
// TeacherSeekExpiryWorker gives.
internal sealed class HallSeekExpiryWorker : PeriodicWorker
{
    // Thirty days is not a deadline anyone acts on to the minute; the sweep is one bounded read that returns nothing almost every time.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<HallSeekExpiryWorker> _logger;

    public HallSeekExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<HallSeekExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker — PeriodicWorker records a failed tick and the next tick is a full retry; the work is
    // idempotent, a request already expired simply is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireHallSeekRequestsHandler>();
        var expired = await expire
            .HandleAsync(new ExpireHallSeekRequestsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("HallSeekExpiry: expired {Count} hall seek request(s) this sweep.", expired);
    }
}
