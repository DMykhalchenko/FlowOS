// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Web.Account;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Seeding;

// FlowOS#11048, layer 3 — the clock around StandGenerationPurge. #12864: it asks at host start and then once an hour, and each time erases what is due. It once purged only on a Sunday 03:00–04:00 UTC tick
// and remembered the day in memory; a host that restarts on every merge to main never carried that state across, and a window of one tick leaves one try a week. What is due is decided by the archive itself
// (a tombstone older than the retention), which survives a restart, so there is nothing to remember: a run that finds nothing erases nothing. It is registered everywhere (the heartbeat guard finds a worker by
// type) and does nothing unless the verification stand is on and the host is not Production; WHAT is erased lives in the purge, this class only decides WHEN.
internal sealed class StandGenerationPurgeService : PeriodicWorker
{
    internal static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly bool _active;

    public StandGenerationPurgeService(WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory,
        IOptions<VerificationStandOptions> stand, Microsoft.Extensions.Hosting.IHostEnvironment environment, ILogger<StandGenerationPurgeService> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _active = stand.Value.Enabled && !environment.IsProduction();
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        if (!_active)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<StandGenerationPurge>().PurgeAsync(cancellationToken).ConfigureAwait(false);
    }
}
