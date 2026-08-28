// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

public interface IPrivacyRequestRepository
{
    Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken);

    // #3855 — the Meta data-deletion callback hands the person back a confirmation code and a status URL,
    // and whoever opens that URL is ANONYMOUS: they may hold no FlowOS credential at all, having only ever
    // signed in through Facebook. So the status lookup is by request id, not by actor.
    Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #3860 — the operator queue. It carries the subject's email, which no other read here does: every
    // other caller already knows whose request it is (it is their own), while the operator is looking at
    // other people's, and a page of bare actor ids would send them to the database to find out whose
    // data to erase — the exact hand-querying this surface exists to replace.
    Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(DateTimeOffset resolvedSince, int limit, CancellationToken cancellationToken);

    // #3915 — still Requested, and either never alerted or last alerted before `alertedBefore`. Ordered
    // oldest-first for the same reason the queue is: the request closest to breaching the one-month
    // deadline is the one an administrator most needs to hear about.
    Task<IReadOnlyList<UnalertedPrivacyRequest>> GetUnalertedAsync(
        DateTimeOffset alertedBefore, int limit, CancellationToken cancellationToken);

    // #4621 — still Requested, never escalated, and made before `requestedBefore`. Ordered oldest-first
    // like everything else on this deadline: the request nearest the promise is the one to name first.
    Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>> GetAwaitingEscalationAsync(
        DateTimeOffset requestedBefore, int limit, CancellationToken cancellationToken);

    // #4678 — a DataExport request with no DataExportPackage row at all, of any status. Ordered
    // oldest-first, same reasoning as every other deadline-driven selection here.
    Task<IReadOnlyList<OrphanedDataExportRequest>> GetOrphanedDataExportRequestsAsync(
        int limit, CancellationToken cancellationToken);

    Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
