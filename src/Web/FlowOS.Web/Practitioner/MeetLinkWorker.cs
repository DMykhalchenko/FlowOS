// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Practitioner;

// DEC-406 (#10259) — the clock of MeetLinkJob. Twenty seconds: the class's own calendar event is made from the outbox within moments of the
// class being saved, and Google creates the conference at once, so the host watching «Створюємо Google Meet…» is waiting on this tick.
internal sealed class MeetLinkWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(20);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MeetLinkWorker> _logger;

    public MeetLinkWorker(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<MeetLinkWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var job = scope.ServiceProvider.GetRequiredService<MeetLinkJob>();
        var settled = await job.RunAsync(cancellationToken).ConfigureAwait(false);
        if (settled > 0)
            _logger.LogInformation("MeetLink: settled {Count} request(s) this run.", settled);
    }
}
