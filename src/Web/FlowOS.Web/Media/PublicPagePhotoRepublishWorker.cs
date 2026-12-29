// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;

namespace FlowOS.Web.Media;

// #13784 — runs PublicPagePhotoRepublisher in the background rather than at start-up: it copies files, and a boot must not wait for the file store.
// Once every row is moved a pass is two reads, so it may stay until the next clean-up of finished back-fills.
internal sealed class PublicPagePhotoRepublishWorker(
    WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, ILogger<PublicPagePhotoRepublishWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PublicPagePhotoRepublisher>().RunAsync(cancellationToken).ConfigureAwait(false);
    }
}
