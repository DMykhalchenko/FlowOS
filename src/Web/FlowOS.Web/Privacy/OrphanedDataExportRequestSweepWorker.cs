// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Platform.Application.Privacy;

namespace FlowOS.Web.Privacy;

/// <summary>
/// #4678 — begins assembly for a DataExport request the automation never covered.
/// </summary>
/// <remarks>
/// <para>Assembly is driven by the <c>DataExportRequested</c> outbox event, delivered exactly once. A
/// request made before <see cref="BeginDataExportPackageAssemblyHandler"/> was registered (#4619 shipped
/// after the outbox already existed) had its event drained with no subscriber and marked handled — there
/// is no redelivery, so nothing would ever pick it up again. Left alone, it reaches #4621's day-21
/// escalation and is reported to administrators as an unfulfilled obligation, which is accurate about the
/// outcome and misleading about the cause: no human dropped it, the automation simply never saw it.</para>
///
/// <para><b>Neighbouring #4668, one level down.</b> That issue is about a package already Built that
/// stalls with no verdict — a periodic pass over <c>data_export_packages</c>. This sweep is the level
/// above it: a pass over <c>privacy_requests</c> for the case where no package row exists at all. The two
/// populations do not overlap — this query explicitly excludes any request that already has a package,
/// of any status (#4678's own query, <see cref="GetOrphanedDataExportRequestsQuery"/>).</para>
///
/// <para>Reuses <see cref="BeginDataExportPackageAssemblyHandler.AssembleForRequestAsync"/> — the exact
/// attempt a fresh <c>DataExportRequested</c> delivery would make, including its own redelivery guard, so
/// a request picked up here and also (impossibly, but not provably so from this worker alone) reached by
/// a live redelivery cannot double-assemble.</para>
/// </remarks>
internal sealed class OrphanedDataExportRequestSweepWorker : PeriodicWorker
{
    // Same cadence as the sibling privacy sweep (UnansweredPrivacyRequestSweepWorker): the population this
    // exists to drain is fixed and shrinking (only requests older than the #4619 deploy can ever match),
    // so a fast tick buys nothing and a slow one costs nothing. The FIRST tick is what matters — it is
    // when a fresh deploy of this fix picks up every request stranded before it.
    internal static readonly TimeSpan SweepInterval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrphanedDataExportRequestSweepWorker> _logger;

    public OrphanedDataExportRequestSweepWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<OrphanedDataExportRequestSweepWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken) => RunCycleAsync(cancellationToken);

    // Internal so a test can drive one cycle directly, same shape as UnansweredPrivacyRequestSweepWorker.
    internal async Task RunCycleAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var orphaned = await sp.GetRequiredService<GetOrphanedDataExportRequestsQueryHandler>()
            .HandleAsync(new GetOrphanedDataExportRequestsQuery(), cancellationToken)
            .ConfigureAwait(false);

        if (orphaned.Count == 0) return;

        var assembler = sp.GetRequiredService<BeginDataExportPackageAssemblyHandler>();
        var assembled = 0;

        foreach (var request in orphaned)
        {
            try
            {
                await assembler.AssembleForRequestAsync(request.ActorId, request.Id, cancellationToken)
                    .ConfigureAwait(false);
                assembled++;
            }
            catch (Exception ex)
            {
                // One request that cannot be assembled must not park every other one behind it for the
                // rest of this cycle — the same lesson as the sibling sweep's per-item catch. Assembly's
                // own failure path already leaves the request in the operator's queue with a reason; this
                // catch is for what escapes that (a scope failure, a cancelled call), not the ordinary case.
                _logger.LogError(ex, "Failed to begin data-export assembly for orphaned request {RequestId}; continuing the sweep.", request.Id.Value);
            }
        }

        _logger.LogInformation(
            "Orphaned data-export request sweep: {Orphaned} request(s) the automation never covered, {Assembled} assembly attempt(s) begun.",
            orphaned.Count, assembled);
    }
}
