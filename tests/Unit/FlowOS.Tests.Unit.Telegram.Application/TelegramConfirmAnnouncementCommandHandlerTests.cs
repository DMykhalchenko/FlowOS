// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Handlers;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramConfirmAnnouncementCommandHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly PlatformActorId Host = new(Guid.NewGuid());
    private const long ConfirmerUserId = 999L;
    private const long ChatId = 555L;

    private static TelegramUpdate ConfirmUpdate(string? code, string? chatType) =>
        new(1, "message", code is null ? "/confirm" : $"/confirm {code}", ConfirmerUserId, ChatId, null, null,
            ChatType: chatType);

    [Fact]
    public void CanHandle_ConfirmMessage_ReturnsTrue()
    {
        var handler = BuildHandler(new FakeGroupLinkCodeRepository(), new FakeAnnouncementChannelRepository());
        Assert.True(handler.CanHandle(ConfirmUpdate("code-abc", "Group")));
    }

    [Fact]
    public void CanHandle_NonConfirmMessage_ReturnsFalse()
    {
        var handler = BuildHandler(new FakeGroupLinkCodeRepository(), new FakeAnnouncementChannelRepository());
        Assert.False(handler.CanHandle(new TelegramUpdate(1, "message", "/start", ConfirmerUserId, ChatId, null, null)));
    }

    [Theory]
    [InlineData("Private")]
    [InlineData("Channel")]
    [InlineData(null)]
    public async Task HandleAsync_WrongChatType_RegistersNothing_AndSendsWrongChatType(string? chatType)
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, "code-abc", DateTimeOffset.UtcNow));
        var channels = new FakeAnnouncementChannelRepository();
        var sender = Substitute.For<INotificationSender>();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        var handler = BuildHandler(codes, channels, sender, botApi);

        await handler.HandleAsync(Tenant, ConfirmUpdate("code-abc", chatType), CancellationToken.None);

        Assert.Empty(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.ConfirmWrongChatType, null, Arg.Any<CancellationToken>());
        // The wrong-chat-type refusal happens before the code is even looked at.
        _ = botApi.DidNotReceive().GetChatMemberAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ValidConfirmInAGroup_RegistersTheChannel_AndSendsSucceeded()
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, "code-abc", DateTimeOffset.UtcNow));
        var channels = new FakeAnnouncementChannelRepository();
        var sender = Substitute.For<INotificationSender>();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, sender, botApi);

        await handler.HandleAsync(Tenant, ConfirmUpdate("code-abc", "Group"), CancellationToken.None);

        Assert.Single(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.ConfirmSucceeded, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_SupergroupWorksTheSameAsGroup()
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, "code-abc", DateTimeOffset.UtcNow));
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi: botApi);

        await handler.HandleAsync(Tenant, ConfirmUpdate("code-abc", "Supergroup"), CancellationToken.None);

        Assert.Single(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task HandleAsync_NonAdminConfirmer_RegistersNothing_AndSendsFailed()
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, "code-abc", DateTimeOffset.UtcNow));
        var channels = new FakeAnnouncementChannelRepository();
        var sender = Substitute.For<INotificationSender>();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Member);
        var handler = BuildHandler(codes, channels, sender, botApi);

        await handler.HandleAsync(Tenant, ConfirmUpdate("code-abc", "Group"), CancellationToken.None);

        Assert.Empty(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.ConfirmFailed, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_BareConfirmWithNoCode_DoesNothing()
    {
        var codes = new FakeGroupLinkCodeRepository();
        var channels = new FakeAnnouncementChannelRepository();
        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(codes, channels, sender);

        await handler.HandleAsync(Tenant, ConfirmUpdate(null, "Group"), CancellationToken.None);

        await sender.DidNotReceive().SendAsync(
            Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<string>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }

    private static TelegramConfirmAnnouncementCommandHandler BuildHandler(
        ITelegramGroupLinkCodeRepository codes,
        ITelegramAnnouncementChannelRepository channels,
        INotificationSender? sender = null,
        ITelegramBotApiPort? botApi = null) =>
        new(
            new ConfirmTelegramAnnouncementChannelHandler(
                codes, channels, botApi ?? Substitute.For<ITelegramBotApiPort>(), TimeProvider.System),
            sender ?? Substitute.For<INotificationSender>());

    private sealed class FakeGroupLinkCodeRepository : ITelegramGroupLinkCodeRepository
    {
        private readonly List<TelegramGroupLinkCode> _store = [];

        public void Seed(TelegramGroupLinkCode code) => _store.Add(code);

        public Task<TelegramGroupLinkCode?> FindByCodeAsync(TenantId tenantId, string code, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c => c.TenantId == tenantId && c.Code == code));

        public Task<TelegramGroupLinkCode?> FindRedeemableForActorAsync(
            TenantId tenantId, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.IssuedByActorId == actorId && c.IsRedeemable(now)));

        public Task AddAsync(TelegramGroupLinkCode linkCode, CancellationToken cancellationToken)
        {
            _store.Add(linkCode);
            return Task.CompletedTask;
        }

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    private sealed class FakeAnnouncementChannelRepository : ITelegramAnnouncementChannelRepository
    {
        private readonly List<TelegramAnnouncementChannel> _store = [];

        public Task<TelegramAnnouncementChannel?> FindActiveByChatIdAsync(
            TenantId tenantId, long telegramChatId, CancellationToken cancellationToken) =>
            Task.FromResult(_store.FirstOrDefault(c =>
                c.TenantId == tenantId && c.TelegramChatId == telegramChatId
                && c.Status == TelegramAnnouncementChannelStatus.Active));

        public Task<TelegramAnnouncementChannel?> FindAsync(
            TenantId tenantId, FlowOS.Modules.Telegram.Domain.ValueObjects.TelegramAnnouncementChannelId id, CancellationToken cancellationToken) =>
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
