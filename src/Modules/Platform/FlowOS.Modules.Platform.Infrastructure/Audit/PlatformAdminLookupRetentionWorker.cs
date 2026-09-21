// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.Audit;

// #5879 — the 24-month retention (PlatformAdminLookupRetention) is enforced by this sweep, not remembered.
// A record of who looked at whom is itself personal data; without a sweep "24 months" would be a sentence.
// Daily is finer than a one-year window needs. The delete is idempotent, so a failed tick is simply retried.
internal sealed class PlatformAdminLookupRetentionWorker : PeriodicWorker
{
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromDays(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PlatformAdminLookupRetentionWorker> _logger;

    public PlatformAdminLookupRetentionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<PlatformAdminLookupRetentionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var purged = await scope.ServiceProvider.GetRequiredService<PurgeExpiredPlatformAdminLookupsHandler>()
            .HandleAsync(DateTimeOffset.UtcNow, cancellationToken)
            .ConfigureAwait(false);

        if (purged > 0)
            _logger.LogInformation("Purged {Count} platform-admin lookup audit row(s) past retention.", purged);
    }
}
