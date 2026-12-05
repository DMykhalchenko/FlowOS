// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Relationships;

// #12147 layer 15 — the clock around SeekMatchSweep. Dark behind Release.Relationships.Seek.
internal sealed class SeekMatchWorker(
    WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<SeekMatchWorker> logger) : PeriodicWorker(heartbeat, logger)
{
    // A class published for the coming fortnight is not urgent to the minute.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        if (!scope.ServiceProvider.GetRequiredService<IReleaseFlagGate>().IsEnabled(ReleaseFlags.RelationshipsSeek))
            return;

        var told = await scope.ServiceProvider.GetRequiredService<SeekMatchSweep>().RunAsync(cancellationToken).ConfigureAwait(false);
        if (told > 0)
            logger.LogInformation("SeekMatch: {Count} notice(s) this sweep.", told);
    }
}
