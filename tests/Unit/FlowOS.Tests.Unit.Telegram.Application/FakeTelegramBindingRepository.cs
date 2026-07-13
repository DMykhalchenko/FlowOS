using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;

namespace FlowOS.Tests.Unit.Telegram.Application;

internal sealed class FakeTelegramBindingRepository : ITelegramIdentityBindingRepository
{
    private readonly List<TelegramIdentityBinding> _store = [];

    public Task<TelegramIdentityBinding?> FindAsync(TenantId tenantId, long telegramUserId, CancellationToken cancellationToken) =>
        Task.FromResult(_store.FirstOrDefault(b => b.TenantId == tenantId && b.TelegramUserId == telegramUserId));

    public Task<TelegramIdentityBinding?> FindActiveByActorIdAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken cancellationToken) =>
        Task.FromResult(_store.FirstOrDefault(b =>
            b.TenantId == tenantId && b.ActorId == actorId && b.Status == TelegramBindingStatus.Active));

    public Task AddAsync(TelegramIdentityBinding binding, CancellationToken cancellationToken)
    {
        _store.Add(binding);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
