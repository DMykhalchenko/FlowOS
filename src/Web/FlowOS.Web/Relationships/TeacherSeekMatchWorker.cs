// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Relationships;

// «Шукаю», kind 2 (#12156 layer 4) — the clock around TeacherSeekSweep, for the reason SeekMatchWorker gives: a row is the teacher's, and a profile that gains the discipline or the city later is reached too.
internal sealed class TeacherSeekMatchWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TeacherSeekMatchWorker> _logger;

    public TeacherSeekMatchWorker(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<TeacherSeekMatchWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // A sweep that throws must not kill the worker: the next tick is a full retry, and the rows are created once per (teacher, request).
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var created = await scope.ServiceProvider.GetRequiredService<TeacherSeekSweep>().RunAsync(cancellationToken).ConfigureAwait(false);
        if (created > 0)
            _logger.LogInformation("TeacherSeekMatch: {Count} row(s) for teachers this sweep.", created);
    }
}
