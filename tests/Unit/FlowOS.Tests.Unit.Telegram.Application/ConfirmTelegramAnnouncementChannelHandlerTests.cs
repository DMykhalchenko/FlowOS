// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class ConfirmTelegramAnnouncementChannelHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Host = new(Guid.NewGuid());
    private const long ChatId = 555L;
    private const long ConfirmerUserId = 999L;
    private const string Code = "code-abc";

    [Fact]
    public async Task Handle_AdminConfirmsAValidCode_RegistersTheChannel()
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now));
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi);

        await handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, "Studio Chat"),
            CancellationToken.None);

        var registered = await channels.FindActiveByChatIdAsync(Tenant, ChatId, CancellationToken.None);
        Assert.NotNull(registered);
        Assert.Equal("Studio Chat", registered!.ChatTitle);
        // The REGISTERING actor is the code's issuer (the authenticated host), not necessarily the
        // Telegram user who physically typed /confirm — the code proves the host half, GetChatMemberAsync
        // proves the group-admin half; they need not be the same person's Telegram account.
        Assert.Equal(Host, registered.RegisteredByActorId);
    }

    [Fact]
    public async Task Handle_CreatorConfirms_RegistersTheChannel()
    {
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now));
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Creator);
        var handler = BuildHandler(codes, channels, botApi);

        await handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None);

        Assert.NotNull(await channels.FindActiveByChatIdAsync(Tenant, ChatId, CancellationToken.None));
    }

    [Theory]
    [InlineData(TelegramChatMemberStatus.Member)]
    [InlineData(TelegramChatMemberStatus.Restricted)]
    [InlineData(TelegramChatMemberStatus.Left)]
    [InlineData(TelegramChatMemberStatus.Kicked)]
    public async Task Handle_NonAdminConfirmer_Refuses_AndLeavesTheCodeUnconsumed(TelegramChatMemberStatus status)
    {
        var code = TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now);
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(code);
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>()).Returns(status);
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.Equal("telegram.announcement_channel.confirmer_not_group_admin", ex.Message);
        // The code must remain unconsumed and redeemable — a refusal here is not the code's fault.
        Assert.True(code.IsRedeemable(Now));
        Assert.Empty(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
    }

    [Fact]
    public async Task Handle_UnknownChatMemberStatus_TreatsNullAsNotAdmin_LeavesCodeUnconsumed()
    {
        var code = TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now);
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(code);
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns((TelegramChatMemberStatus?)null);
        var handler = BuildHandler(codes, channels, botApi);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.True(code.IsRedeemable(Now));
    }

    [Fact]
    public async Task Handle_ChatAlreadyRegistered_Refuses_AndLeavesTheCodeUnconsumed()
    {
        var code = TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now);
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(code);
        var channels = new FakeAnnouncementChannelRepository();
        channels.Seed(TelegramAnnouncementChannel.Register(Tenant, ChatId, "Existing", Host, Now));
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, "New Title"),
            CancellationToken.None));

        Assert.Equal("telegram.announcement_channel.chat_already_registered", ex.Message);
        // Exactly one channel exists for this chat — the confirm attempt did not add a second row.
        Assert.Single(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
        // Caught in review: the first version consumed the code BEFORE this check, permanently burning a
        // good, unused credential on a failure that had nothing to do with it.
        Assert.True(code.IsRedeemable(Now));
    }

    [Fact]
    public async Task Handle_ExpiredCode_Refuses()
    {
        var issuedAt = Now.AddMinutes(-30); // beyond TelegramLinkCode.Lifetime (15 minutes)
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, Code, issuedAt));
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.Equal("telegram.group_link_code_expired", ex.Message);
    }

    [Fact]
    public async Task Handle_ReusedCode_Refuses()
    {
        var code = TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now);
        code.Consume(Now); // already used, e.g. by an earlier successful /confirm
        var codes = new FakeGroupLinkCodeRepository();
        codes.Seed(code);
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.Equal("telegram.group_link_code_already_used", ex.Message);
    }

    [Fact]
    public async Task Handle_UnknownCode_Refuses()
    {
        var codes = new FakeGroupLinkCodeRepository();
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, "not-a-real-code", ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.Equal("telegram.group_link_code_not_found", ex.Message);
        // Never touches the bot API for a code that does not even exist.
        _ = botApi.DidNotReceive().GetChatMemberAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    // #2591's lost-race contract, reused verbatim for the group code.
    [Fact]
    public async Task Handle_LostConcurrencyRaceOnConsume_Refuses()
    {
        var codes = new FakeGroupLinkCodeRepository { SaveSucceeds = false };
        codes.Seed(TelegramGroupLinkCode.Issue(Tenant, Host, Code, Now));
        var channels = new FakeAnnouncementChannelRepository();
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.GetChatMemberAsync(Tenant, ChatId, ConfirmerUserId, Arg.Any<CancellationToken>())
            .Returns(TelegramChatMemberStatus.Administrator);
        var handler = BuildHandler(codes, channels, botApi);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(
            new ConfirmTelegramAnnouncementChannelCommand(Tenant, Code, ConfirmerUserId, ChatId, null),
            CancellationToken.None));

        Assert.Equal("telegram.group_link_code_already_used", ex.Message);
        Assert.Empty(await channels.ListByTenantAsync(Tenant, CancellationToken.None));
    }

    private static ConfirmTelegramAnnouncementChannelHandler BuildHandler(
        ITelegramGroupLinkCodeRepository codes,
        ITelegramAnnouncementChannelRepository channels,
        ITelegramBotApiPort botApi) =>
        new(codes, channels, botApi, new FakeTimeProvider(Now));

    private sealed class FakeGroupLinkCodeRepository : ITelegramGroupLinkCodeRepository
    {
        private readonly List<TelegramGroupLinkCode> _store = [];

        public bool SaveSucceeds { get; init; } = true;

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

        public Task<bool> SaveChangesAsync(CancellationToken cancellationToken) => Task.FromResult(SaveSucceeds);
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
