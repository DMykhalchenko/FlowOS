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
//
// #4668 added a second pass, deliberately in this SAME worker rather than a new one: both are periodic
// passes over platform.data_export_packages, but they answer different questions and one fix does not
// answer the other. Collection asks "has a DELIVERED package's link outlived its usefulness" — the
// obligation was met, and this is cleanup. Stall-failure asks "did a BUILT package's delivery ever get a
// VERDICT at all" — the obligation may never be met, because the notification transport is misconfigured
// or a dispatcher died mid-flight, and nothing else will ever notice. Order matters: stall-failure runs
// FIRST, so a package it just failed cannot also be read by collection in the same tick (collection reads
// ArtifactRef, which Fail() does not clear — a failed package is not a reason to also treat it as
// collectible; keeping the passes in this order avoids the two ever needing to agree about it explicitly).
internal sealed class DataExportArchiveCollectionWorker : PeriodicWorker
{
    // The link lives seven days (DataExportDeliveryLink.Lifetime); hourly is far more responsive than that
    // window needs and the query is cheap — bounded by how many packages currently hold an uncollected
    // archive at all, not by the whole table. The same cadence suits the stall pass: the timeout it checks
    // against is 24 hours (DataExportDeliveryStallTimeout), so an hourly tick finds a stalled package
    // within an hour of crossing it, not up to a day late.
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
    // next tick is a full retry; the work is idempotent (DataExportPackage.Collect, DataExportPackage.Fail
    // and the store's own DeleteAsync all no-op or safely re-decide on what a previous partial tick
    // already touched), so a retry of a partially-done batch is safe.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var now = DateTimeOffset.UtcNow;

        var stalled = await scope.ServiceProvider.GetRequiredService<FailStalledDataExportPackagesHandler>()
            .HandleAsync(new FailStalledDataExportPackagesCommand(now), cancellationToken)
            .ConfigureAwait(false);

        if (stalled > 0)
        {
            _logger.LogWarning(
                "Failed {Count} data-export package(s) whose delivery had no verdict after {Timeout} — the "
                + "request stays open for the manual path.", stalled, DataExportDeliveryStallTimeout.Value);
        }

        var collected = await scope.ServiceProvider.GetRequiredService<CollectExpiredDataExportArchivesHandler>()
            .HandleAsync(new CollectExpiredDataExportArchivesCommand(now), cancellationToken)
            .ConfigureAwait(false);

        if (collected > 0)
            _logger.LogInformation("Collected {Count} data-export archive(s) past their delivery link's expiry.", collected);
    }
}
