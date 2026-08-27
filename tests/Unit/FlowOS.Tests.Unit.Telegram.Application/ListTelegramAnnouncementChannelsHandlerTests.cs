// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class ListTelegramAnnouncementChannelsHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Registrant = new(Guid.NewGuid());

    [Fact]
    public async Task Handle_ListsBothActiveAndRevokedChannels_ForTheSettingsScreen()
    {
        var active = TelegramAnnouncementChannel.Register(Tenant, 111L, "Active Chat", Registrant, Now);
        var revoked = TelegramAnnouncementChannel.Register(Tenant, 222L, "Revoked Chat", Registrant, Now);
        revoked.Revoke(Registrant, "no longer needed", Now.AddHours(1));

        var repository = new FakeAnnouncementChannelRepository();
        repository.Seed(active);
        repository.Seed(revoked);
        var handler = new ListTelegramAnnouncementChannelsHandler(repository);

        var result = await handler.HandleAsync(new ListTelegramAnnouncementChannelsQuery(Tenant), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Contains(result, c => c.TelegramChatId == 111L && c.Status == TelegramAnnouncementChannelStatus.Active);
        Assert.Contains(result, c => c.TelegramChatId == 222L && c.Status == TelegramAnnouncementChannelStatus.Revoked);
    }

    [Fact]
    public async Task Handle_DoesNotLeakAnotherTenantsChannels()
    {
        var otherTenant = TenantId.New();
        var repository = new FakeAnnouncementChannelRepository();
        repository.Seed(TelegramAnnouncementChannel.Register(otherTenant, 333L, "Other Studio", Registrant, Now));
        var handler = new ListTelegramAnnouncementChannelsHandler(repository);

        var result = await handler.HandleAsync(new ListTelegramAnnouncementChannelsQuery(Tenant), CancellationToken.None);

        Assert.Empty(result);
    }

    private sealed class FakeAnnouncementChannelRepository : ITelegramAnnouncementChannelRepository
    {
        private readonly List<TelegramAnnouncementChannel> _store = [];

        public void Seed(TelegramAnnouncementChannel channel) => _store.Add(channel);

        public Task<TelegramAnnouncementChannel?> FindActiveByChatIdAsync(
            TenantId tenantId, long telegramChatId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.TelegramChatId == telegramChatId
                && c.Status == TelegramAnnouncementChannelStatus.Active));

        public Task<TelegramAnnouncementChannel?> FindAsync(
            TenantId tenantId, TelegramAnnouncementChannelId id, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Id == id));

        public Task<IReadOnlyList<TelegramAnnouncementChannel>> ListByTenantAsync(
            TenantId tenantId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TelegramAnnouncementChannel>>(
                _store.Where(c => c.TenantId == tenantId).ToList());

        public Task AddAsync(TelegramAnnouncementChannel channel, CancellationToken cancellationToken)
        {
            _store.Add(channel);
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
