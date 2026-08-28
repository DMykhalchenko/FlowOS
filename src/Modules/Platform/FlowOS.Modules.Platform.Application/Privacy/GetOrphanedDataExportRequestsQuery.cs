// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Still-open DataExport requests that no <see cref="DataExportPackage"/> was ever begun for (#4678).
/// </summary>
/// <remarks>
/// <para>Assembly is driven by the <c>DataExportRequested</c> outbox event, delivered exactly once. A
/// request made before <c>BeginDataExportPackageAssemblyHandler</c> (#4619) was registered had its event
/// drained with no subscriber, marked handled, and never redelivered — the request then sits in
/// <c>Requested</c> forever, with nothing distinguishing it from one still being worked. There is no flag
/// for "the automation never covered this"; the only honest test is the one this query runs: a DataExport
/// request with no package row at all, of any status. A <c>Failed</c> package still counts as covered —
/// the automation tried and the request is already in the operator's queue with a reason; only the total
/// absence of a package means the automation never ran.</para>
///
/// <para>Left uncaught, these reach #4621's day-21 escalation and are reported to administrators as an
/// unfulfilled obligation — accurate about the outcome, misleading about the cause: no human dropped
/// them, the automation simply never saw them. This sweep exists so they get the SAME automated attempt
/// every later request gets, rather than skipping straight to "somebody's problem now."</para>
/// </remarks>
public sealed record GetOrphanedDataExportRequestsQuery;

/// <summary>The little a sweep needs to begin assembly for a request: which one, and whose it is.</summary>
public sealed record OrphanedDataExportRequest(
    PrivacyRequestId Id,
    PlatformActorId ActorId,
    DateTimeOffset RequestedAtUtc);

public sealed class GetOrphanedDataExportRequestsQueryHandler
{
    // A bound, not a page — same reasoning as GetUnalertedPrivacyRequestsQueryHandler: an orphaned
    // request is rare (it exists only from before #4619 shipped, a fixed and shrinking population), and
    // whatever this tick does not reach, the next one does.
    private const int Limit = 50;

    private readonly IPrivacyRequestRepository _repository;

    public GetOrphanedDataExportRequestsQueryHandler(IPrivacyRequestRepository repository)
        => _repository = repository;

    public Task<IReadOnlyList<OrphanedDataExportRequest>> HandleAsync(
        GetOrphanedDataExportRequestsQuery query, CancellationToken cancellationToken)
        => _repository.GetOrphanedDataExportRequestsAsync(Limit, cancellationToken);
}
