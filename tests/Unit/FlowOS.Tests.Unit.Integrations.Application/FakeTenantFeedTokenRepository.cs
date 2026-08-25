using FlowOS.BuildingBlocks.Domain.Feeds;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.Entities;

namespace FlowOS.Tests.Unit.Integrations.Application;

internal sealed class FakeTenantFeedTokenRepository : ITenantFeedTokenRepository
{
    private readonly List<TenantFeedToken> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public Task<TenantFeedToken?> FindAsync(TenantId tenantId, FeedKind kind, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(t => t.TenantId == tenantId && t.Kind == kind));

    public Task<TenantFeedToken?> FindByValueAsync(FeedTokenValue tokenValue, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(t => t.TokenValue == tokenValue));

    public Task AddAsync(TenantFeedToken token, CancellationToken cancellationToken)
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
