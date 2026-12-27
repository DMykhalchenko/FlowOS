// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Privacy;

public sealed class PrivacyRequestRepository : IPrivacyRequestRepository
{
    private readonly PlatformDbContext _db;
    public PrivacyRequestRepository(PlatformDbContext db) => _db = db;

    public Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken)
        => _db.PrivacyRequests.FirstOrDefaultAsync(
            r => r.ActorId == actorId && r.RequestType == requestType && r.Status == PrivacyRequestStatus.Requested,
            cancellationToken);

    public Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken)
        => _db.PrivacyRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PrivacyRequests.Where(r => r.ActorId == actorId).ToListAsync(cancellationToken);

    // Two round trips rather than a join, deliberately: ActorId and the enums are value-converted, and
    // EF does not translate member access (.Value) or .ToString() on a converted property — a single
    // projected join compiles and then throws at runtime, or silently evaluates client-side. Both
    // queries below translate whole, and this surface reads at most `limit` rare rows.
    //
    // The email comes from AspNetUsers, which this same DbContext owns (PlatformDbContext IS the
    // IdentityDbContext), so this is one module reading its own data, not a boundary crossing. A missing
    // user leaves the row with a null email instead of dropping it: an account already gone from under a
    // still-open request is precisely the row an operator must not lose track of.
    public async Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(
        DateTimeOffset resolvedSince, int limit, CancellationToken cancellationToken)
    {
        // Pending OLDEST first — this queue is driven by a deadline, so the request closest to breaching
        // it is the one to work next. That is the opposite of the newest-first ledger at /platform/legal,
        // and the difference is the point. The resolved tail below is re-sorted newest-first in memory:
        // there its only job is answering "did I already do this one?".
        // #11449 — two reads, each cut by ITS OWN order. One query cut by «requested first, then oldest request» before the closed half was re-sorted
        // by when it was resolved: over the limit the cut dropped the closed requests with the NEWEST request date, which are usually the ones
        // resolved last — exactly the ones «did I already do this one?» is asked about. The open half keeps the deadline order; what room it leaves
        // goes to the closed half, newest resolution first.
        var open = await _db.PrivacyRequests
            .Where(r => r.Status == PrivacyRequestStatus.Requested)
            .OrderBy(r => r.RequestedAtUtc).ThenBy(r => r.Id)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A request the person withdrew (Cancelled, DEC-326) is in neither half: it was never resolved by anyone and leaves the queue.
        var closed = await _db.PrivacyRequests
            .Where(r => r.Status != PrivacyRequestStatus.Requested && r.Status != PrivacyRequestStatus.Cancelled && r.ResolvedAtUtc >= resolvedSince)
            .OrderByDescending(r => r.ResolvedAtUtc).ThenByDescending(r => r.Id)
            .Take(Math.Max(0, limit - open.Count))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var requests = open.Concat(closed).ToList();

        var actorIds = requests.Select(r => r.ActorId.Value).Distinct().ToList();
        var emails = await _db.Users
            .Where(u => actorIds.Contains(u.Id))
            .Select(u => new { u.Id, u.Email })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var emailByActor = emails.ToDictionary(u => u.Id, u => u.Email);

        return [.. requests.Select(r => new PrivacyRequestQueueItem(
            r.Id.Value,
            r.ActorId.Value,
            emailByActor.GetValueOrDefault(r.ActorId.Value),
            r.RequestType.ToString(),
            r.Status.ToString(),
            r.RequestedAtUtc,
            r.ResolvedBy,
            r.ResolvedAtUtc,
            r.ResolutionNote,
            r.ArtifactReference,
            [.. r.Steps.Select(x => new PrivacyRequestStepItem(x.Kind.ToString(), x.Actor, x.AtUtc, x.Done, x.Total))],
            r.SpacesRemindedAtUtc))];
    }

    // #3915 — the sweep's selection. `AdministratorsAlertedAtUtc == null` is not a special case bolted on
    // beside the age test: it IS the majority case, covering both a request alerted into an empty room
    // and every request that predates the #3883 consumers, and it must never be collapsed into a
    // comparison — `null < alertedBefore` is null in SQL, so a filter written only as `<` silently drops
    // exactly the rows this exists to find.
    public async Task<IReadOnlyList<UnalertedPrivacyRequest>> GetUnalertedAsync(
        DateTimeOffset alertedBefore, int limit, CancellationToken cancellationToken)
    {
        var requests = await _db.PrivacyRequests
            .Where(r => r.Status == PrivacyRequestStatus.Requested)
            .Where(r => r.AdministratorsAlertedAtUtc == null || r.AdministratorsAlertedAtUtc < alertedBefore)
            .OrderBy(r => r.RequestedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. requests.Select(r => new UnalertedPrivacyRequest(r.Id, r.RequestType, r.RequestedAtUtc))];
    }

    // #4621 — the escalation's selection. `EscalatedAtUtc == null` is the whole idempotency guard, and it
    // is written as an equality for the same reason the reminder's null test is: `null < x` is null in
    // SQL, so a comparison would silently drop every row that has never been escalated — which is every
    // row this exists to find.
    public async Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>> GetAwaitingEscalationAsync(
        DateTimeOffset requestedBefore, int limit, CancellationToken cancellationToken)
    {
        var requests = await _db.PrivacyRequests
            .Where(r => r.Status == PrivacyRequestStatus.Requested)
            .Where(r => r.EscalatedAtUtc == null)
            .Where(r => r.RequestedAtUtc <= requestedBefore)
            .OrderBy(r => r.RequestedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. requests.Select(r => new PrivacyRequestAwaitingEscalation(r.Id, r.RequestType, r.RequestedAtUtc))];
    }

    // #4678 — a DataExport request the assembly automation never covered. `Any()` against
    // DataExportPackages translates to a correlated NOT EXISTS, and it deliberately tests for ANY
    // package row, not an absence-of-Built/Delivered: a Failed package still means the automation ran
    // and the request is already in the operator's queue with a reason — only zero rows means it never
    // saw the request at all.
    public async Task<IReadOnlyList<OrphanedDataExportRequest>> GetOrphanedDataExportRequestsAsync(
        int limit, CancellationToken cancellationToken)
    {
        var requests = await _db.PrivacyRequests
            .Where(r => r.RequestType == PrivacyRequestType.DataExport && r.Status == PrivacyRequestStatus.Requested)
            .Where(r => !_db.DataExportPackages.Any(p => p.PrivacyRequestId == r.Id))
            .OrderBy(r => r.RequestedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return [.. requests.Select(r => new OrphanedDataExportRequest(r.Id, r.ActorId, r.RequestedAtUtc))];
    }

    public Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken)
    {
        _db.PrivacyRequests.Add(request);
        return Task.CompletedTask;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateConcurrencyException ex) when (!ex.IsDatabaseAbort())
        {
            _db.ChangeTracker.Clear();
            throw new InvalidOperationException(PrivacyRequestConflict.Code);
        }
    }
}
