using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakePrivacyRequestRepository : IPrivacyRequestRepository
{
    private readonly List<PrivacyRequest> _stored = [];

    public Task<PrivacyRequest?> FindOpenRequestAsync(PlatformActorId actorId, PrivacyRequestType requestType, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(r =>
            r.ActorId == actorId && r.RequestType == requestType && r.Status == PrivacyRequestStatus.Requested));

    // #3855 — the by-id lookup the anonymous /data-deletion status page needs.
    public Task<PrivacyRequest?> FindByIdAsync(PrivacyRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(r => r.Id == id));

    public Task<IReadOnlyList<PrivacyRequest>> GetAllByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PrivacyRequest>>([.. _stored.Where(r => r.ActorId == actorId)]);

    // #3860 — the operator queue. The subject email the real repository joins in is left null here:
    // these tests exercise the handler's windowing and ordering, not Identity.
    public Task<IReadOnlyList<PrivacyRequestQueueItem>> GetQueueAsync(
        DateTimeOffset resolvedSince, int limit, CancellationToken cancellationToken)
    {
        // Mirrors the real repository's order: pending oldest-first (a deadline queue works the oldest
        // request next), then the resolved tail newest-first.
        var window = _stored.Where(r => r.Status == PrivacyRequestStatus.Requested || r.ResolvedAtUtc >= resolvedSince);

        PrivacyRequest[] ordered =
        [
            .. window.Where(r => r.Status == PrivacyRequestStatus.Requested).OrderBy(r => r.RequestedAtUtc),
            .. window.Where(r => r.Status != PrivacyRequestStatus.Requested).OrderByDescending(r => r.ResolvedAtUtc),
        ];

        return Task.FromResult<IReadOnlyList<PrivacyRequestQueueItem>>(
        [
            .. ordered.Take(limit).Select(r => new PrivacyRequestQueueItem(
                r.Id.Value,
                r.ActorId.Value,
                null,
                r.RequestType.ToString(),
                r.Status.ToString(),
                r.RequestedAtUtc,
                r.ResolvedBy,
                r.ResolvedAtUtc,
                r.ResolutionNote,
                r.ArtifactReference))
        ]);
    }

    // #3915 — the sweep's selection, mirroring the real repository's filter exactly, including the half
    // that is easiest to lose: a never-alerted request (null) is IN, and a `<` comparison alone would
    // drop it. That is the majority of what this query exists to find.
    public Task<IReadOnlyList<UnalertedPrivacyRequest>> GetUnalertedAsync(
        DateTimeOffset alertedBefore, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<UnalertedPrivacyRequest>>(
        [
            .. _stored
                .Where(r => r.Status == PrivacyRequestStatus.Requested)
                .Where(r => r.AdministratorsAlertedAtUtc is null || r.AdministratorsAlertedAtUtc < alertedBefore)
                .OrderBy(r => r.RequestedAtUtc)
                .Take(limit)
                .Select(r => new UnalertedPrivacyRequest(r.Id, r.RequestType, r.RequestedAtUtc))
        ]);

    // #4621 — the escalation's selection, mirroring the real repository's filter: open, never escalated,
    // old enough. The null test is an equality here for the same reason it is one there.
    public Task<IReadOnlyList<PrivacyRequestAwaitingEscalation>> GetAwaitingEscalationAsync(
        DateTimeOffset requestedBefore, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<PrivacyRequestAwaitingEscalation>>(
        [
            .. _stored
                .Where(r => r.Status == PrivacyRequestStatus.Requested)
                .Where(r => r.EscalatedAtUtc is null)
                .Where(r => r.RequestedAtUtc <= requestedBefore)
                .OrderBy(r => r.RequestedAtUtc)
                .Take(limit)
                .Select(r => new PrivacyRequestAwaitingEscalation(r.Id, r.RequestType, r.RequestedAtUtc))
        ]);

    public Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken)
    {
        _stored.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
