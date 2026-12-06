// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Relationships.Application.Commands;

namespace FlowOS.Web.Relationships;

// «Шукаю», kind 2 (#12156) — the clock around ExpireTeacherSeekRequestsHandler. A space's request that nobody withdrew would stay Open
// forever: it keeps its discipline taken and keeps showing on the public page. A background job, for the reason SessionInterestExpiryWorker gives.
internal sealed class TeacherSeekExpiryWorker : PeriodicWorker
{
    // Thirty days is not a deadline anyone acts on to the minute; the sweep is one bounded read that returns nothing almost every time.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<TeacherSeekExpiryWorker> _logger;

    public TeacherSeekExpiryWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        TimeProvider timeProvider,
        ILogger<TeacherSeekExpiryWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker — PeriodicWorker records a failed tick and the next tick
    // is a full retry; the work is idempotent, a request already expired simply is not found again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var expire = scope.ServiceProvider.GetRequiredService<ExpireTeacherSeekRequestsHandler>();
        var expired = await expire
            .HandleAsync(new ExpireTeacherSeekRequestsCommand(_timeProvider.GetUtcNow()), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("TeacherSeekExpiry: expired {Count} teacher seek request(s) this sweep.", expired);
    }
}
