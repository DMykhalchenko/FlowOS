using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Messenger.Application;

internal sealed class FakeMessengerBindingRepository : IMessengerIdentityBindingRepository
{
    private readonly List<MessengerIdentityBinding> _store = [];

    public Task<MessengerIdentityBinding?> FindAsync(
        TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId,
        CancellationToken cancellationToken) =>
        Task.FromResult(_store.FirstOrDefault(b =>
            b.TenantId == tenantId && b.PageId == pageId && b.Surface == surface && b.PageScopedUserId == pageScopedUserId));

    public Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(
        TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface,
        CancellationToken cancellationToken) =>
        Task.FromResult(_store.FirstOrDefault(b =>
            b.TenantId == tenantId && b.ActorId == actorId && b.PageId == pageId && b.Surface == surface
            && b.Status == MessengerBindingStatus.Active));

    public Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(
        TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<MessengerIdentityBinding>>(
            _store.Where(b => b.TenantId == tenantId && b.ActorId == actorId).ToList());

    public Task AddAsync(MessengerIdentityBinding binding, CancellationToken cancellationToken)
    {
        _store.Add(binding);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
