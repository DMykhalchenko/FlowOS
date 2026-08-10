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

    public Task AddAsync(PrivacyRequest request, CancellationToken cancellationToken)
    {
        _stored.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => Task.CompletedTask;
}
