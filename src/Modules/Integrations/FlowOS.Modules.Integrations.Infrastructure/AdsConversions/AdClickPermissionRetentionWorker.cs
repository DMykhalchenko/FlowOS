// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

// DEC-456, rule 6 — the click mark and the user agent are kept at most 7 days. Hourly, so a row does not outlive its term by a day; the delete
// is idempotent, so a failed tick is simply retried. It runs with the release flag off too: what was kept must still go.
internal sealed class AdClickPermissionRetentionWorker(
    WorkerHeartbeatContext heartbeat,
    IServiceScopeFactory scopeFactory,
    TimeProvider clock,
    ILogger<AdClickPermissionRetentionWorker> logger)
    : PeriodicWorker(heartbeat, logger)
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var now = clock.GetUtcNow();
        var purged = await scope.ServiceProvider.GetRequiredService<IAdClickPermissionRepository>()
            .DeleteExpiredAsync(now, cancellationToken)
            .ConfigureAwait(false);
        // A conversion older than that is one Meta refuses; it names a booking, so it does not stay either.
        await scope.ServiceProvider.GetRequiredService<IPendingAdsConversionRepository>()
            .DeleteRecordedBeforeAsync(now - AdClickPermission.Lifetime, cancellationToken)
            .ConfigureAwait(false);

        if (purged > 0)
            logger.LogInformation("Purged {Count} ad click permission(s) past their term.", purged);
    }
}
