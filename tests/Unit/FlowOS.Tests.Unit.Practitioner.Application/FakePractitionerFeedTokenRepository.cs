using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Feeds;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakePractitionerFeedTokenRepository : IPractitionerFeedTokenRepository
{
    private readonly List<PractitionerFeedToken> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public Task<PractitionerFeedToken?> FindAsync(PlatformActorId actorId, FeedKind kind, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(t => t.ActorId == actorId && t.Kind == kind));

    public Task<PractitionerFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(t => t.TokenValue == tokenValue));

    public Task AddAsync(PractitionerFeedToken token, CancellationToken cancellationToken)
    {
        _store.Add(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
