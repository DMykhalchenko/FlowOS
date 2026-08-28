// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Privacy;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

// #4666 — THE THING THAT MOVES THE CLOCK for data-export archives. Nothing deleted the assembled bytes
// when a package's delivery link ran out, which was an accepted gap while nothing assembled one; #4619
// made the automated path live, so the store stops being empty at the first live request and the gap
// becomes a control that is owed. A single module (Platform owns both DataExportPackage and
// IPrivacyExportStore), so this lives in Infrastructure directly rather than being composed in Web —
// mirrors PaymentExpiryWorker's shape, not ClassLifecycleSweeper's (which crosses modules and so must be).
internal sealed class DataExportArchiveCollectionWorker : PeriodicWorker
{
    // The link lives seven days (DataExportDeliveryLink.Lifetime); hourly is far more responsive than that
    // window needs and the query is cheap — bounded by how many packages currently hold an uncollected
    // archive at all, not by the whole table.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<DataExportArchiveCollectionWorker> _logger;

    public DataExportArchiveCollectionWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<DataExportArchiveCollectionWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // Sweeps immediately, before the first tick: a deploy is exactly when a backlog left by downtime
    // should drain, not wait up to an hour to start.
    //
    // A failed sweep must not kill the worker — PeriodicWorker logs it, records a failed tick, and the
    // next tick is a full retry; the work is idempotent (DataExportPackage.Collect and the store's own
    // DeleteAsync both no-op on what is already gone), so a retry of a partially-done batch is safe.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<CollectExpiredDataExportArchivesHandler>();

        var collected = await handler
            .HandleAsync(new CollectExpiredDataExportArchivesCommand(DateTimeOffset.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        if (collected > 0)
            _logger.LogInformation("Collected {Count} data-export archive(s) past their delivery link's expiry.", collected);
    }
}
