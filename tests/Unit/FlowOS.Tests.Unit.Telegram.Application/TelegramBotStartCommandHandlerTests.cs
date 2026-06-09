using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Handlers;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Modules.Telegram.Domain.Entities;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramBotStartCommandHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const long UserId = 111L;
    private const long ChatId = 222L;

    private static TelegramUpdate StartUpdate() =>
        new(1, "message", "/start", UserId, ChatId, null, null);

    private static TelegramUpdate NonStartUpdate() =>
        new(1, "message", "/help", UserId, ChatId, null, null);

    [Fact]
    public void CanHandle_StartMessage_ReturnsTrue()
    {
        var handler = BuildHandler(new FakeTelegramBindingRepository());
        Assert.True(handler.CanHandle(StartUpdate()));
    }

    [Fact]
    public void CanHandle_NonStartMessage_ReturnsFalse()
    {
        var handler = BuildHandler(new FakeTelegramBindingRepository());
        Assert.False(handler.CanHandle(NonStartUpdate()));
    }

    [Fact]
    public async Task HandleAsync_NewUser_CreatesPendingBindingAndSendsOnboardingPrompt()
    {
        var repo = new FakeTelegramBindingRepository();
        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        var binding = await new GetTelegramIdentityBindingHandler(repo)
            .HandleAsync(new GetTelegramIdentityBindingQuery(Tenant, UserId), CancellationToken.None);

        Assert.NotNull(binding);
        Assert.Equal(TelegramBindingStatus.Pending, binding.Status);
        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartOnboardingPrompt, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_ActiveBinding_SendsWelcomeBack()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, Guid.NewGuid(), null, null), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartWelcomeBack, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HandleAsync_RevokedBinding_SendsRevoked()
    {
        var repo = new FakeTelegramBindingRepository();
        var bind = new BindTelegramIdentityHandler(repo);
        await bind.HandleAsync(new BindTelegramIdentityCommand(Tenant, UserId, ChatId, null, null, null), CancellationToken.None);
        var revoke = new RevokeTelegramBindingHandler(repo);
        await revoke.HandleAsync(new RevokeTelegramBindingCommand(Tenant, UserId, "test"), CancellationToken.None);

        var sender = Substitute.For<INotificationSender>();
        var handler = BuildHandler(repo, sender);

        await handler.HandleAsync(Tenant, StartUpdate(), CancellationToken.None);

        await sender.Received(1).SendAsync(
            Tenant, ChatId, TelegramTemplateKeys.StartRevoked, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    private static TelegramBotStartCommandHandler BuildHandler(
        FakeTelegramBindingRepository repo,
        INotificationSender? sender = null)
    {
        var configProvider = Substitute.For<ITelegramBotConfigurationProvider>();
        configProvider.GetByTenantIdAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns((TelegramBotConfiguration?)null);

        return new TelegramBotStartCommandHandler(
            new BindTelegramIdentityHandler(repo),
            new GetTelegramIdentityBindingHandler(repo),
            new UpdateLastSeenHandler(repo),
            sender ?? Substitute.For<INotificationSender>(),
            configProvider);
    }
}
