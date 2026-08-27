// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class RevokeTelegramAnnouncementChannelHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Registrant = new(Guid.NewGuid());
    private const long ChatId = 555L;

    // Any host may revoke — not only whoever originally registered the channel (T1's own ruling).
    [Fact]
    public async Task Handle_RevokeByADifferentHost_Succeeds()
    {
        var channel = TelegramAnnouncementChannel.Register(Tenant, ChatId, "Studio Chat", Registrant, Now.AddDays(-1));
        var repository = new FakeAnnouncementChannelRepository();
        repository.Seed(channel);
        var otherHost = new PlatformActorId(Guid.NewGuid());
        var handler = new RevokeTelegramAnnouncementChannelHandler(repository, new FakeTimeProvider(Now));

        await handler.HandleAsync(
            new RevokeTelegramAnnouncementChannelCommand(Tenant, channel.Id, otherHost, "no longer needed"),
            CancellationToken.None);

        Assert.Equal(TelegramAnnouncementChannelStatus.Revoked, channel.Status);
        Assert.Equal(otherHost, channel.RevokedByActorId);
    }

    [Fact]
    public async Task Handle_UnknownChannel_Refuses()
    {
        var repository = new FakeAnnouncementChannelRepository();
        var handler = new RevokeTelegramAnnouncementChannelHandler(repository, new FakeTimeProvider(Now));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new RevokeTelegramAnnouncementChannelCommand(
                Tenant, TelegramAnnouncementChannelId.New(), Registrant, "reason"),
            CancellationToken.None));

        Assert.Equal("telegram.announcement_channel.not_found", ex.Message);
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

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
