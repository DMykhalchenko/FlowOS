// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.KnownDevices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.KnownDevices;

// DEC-337 item 5 — the 90 days after last_seen are enforced by this sweep. Daily is finer than a three-month window needs; the delete is
// idempotent, so a failed tick is simply retried.
internal sealed class KnownDeviceRetentionWorker(
    WorkerHeartbeatContext heartbeat,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<KnownDeviceRetentionWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromDays(1);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var purged = await scope.ServiceProvider.GetRequiredService<PurgeExpiredKnownDevicesHandler>()
            .HandleAsync(clock.GetUtcNow(), cancellationToken)
            .ConfigureAwait(false);

        if (purged > 0)
            logger.LogInformation("Purged {Count} known-device record(s) past retention.", purged);
    }
}
