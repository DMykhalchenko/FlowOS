using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application.Commands;
using FlowOS.Modules.Telegram.Application.Ports;
using FlowOS.Modules.Telegram.Domain.Entities;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramBotAdminHandlerTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private const string ValidToken = "1234567890:ABCDEFabcdef";
    private const string BaseUrl = "https://studio.example.com";

    // ── ConnectTelegramBotHandler ──────────────────────────────────────────

    [Fact]
    public async Task Connect_returns_error_when_token_invalid()
    {
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.ValidateBotTokenAsync(default!, default).ReturnsForAnyArgs((TelegramBotInfo?)null);
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        var handler = new ConnectTelegramBotHandler(botApi, configs, [], NullLogger<ConnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new ConnectTelegramBotCommand(TenantId, ValidToken, BaseUrl), default);

        Assert.False(result.Success);
        Assert.Equal("telegram.bot.invalid_token", result.Error);
        await configs.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Connect_returns_error_when_webhook_registration_fails()
    {
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.ValidateBotTokenAsync(default!, default).ReturnsForAnyArgs(new TelegramBotInfo(1, "mybot", "My Bot"));
        botApi.RegisterWebhookAsync(default!, default!, default!, default)
              .ThrowsAsyncForAnyArgs(new Exception("network error"));
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        var handler = new ConnectTelegramBotHandler(botApi, configs, [], NullLogger<ConnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new ConnectTelegramBotCommand(TenantId, ValidToken, BaseUrl), default);

        Assert.False(result.Success);
        Assert.Equal("telegram.bot.webhook_registration_failed", result.Error);
        await configs.DidNotReceive().SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Connect_creates_new_config_when_none_exists()
    {
        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.ValidateBotTokenAsync(default!, default).ReturnsForAnyArgs(new TelegramBotInfo(1, "mybot", "My Bot"));
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(TenantId, default).ReturnsForAnyArgs((TelegramBotConfig?)null);
        var handler = new ConnectTelegramBotHandler(botApi, configs, [], NullLogger<ConnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new ConnectTelegramBotCommand(TenantId, ValidToken, BaseUrl), default);

        Assert.True(result.Success);
        Assert.Equal("mybot", result.BotUsername);
        Assert.Contains("/telegram/webhook/", result.WebhookUrl);
        await configs.Received(1).AddAsync(Arg.Any<TelegramBotConfig>(), Arg.Any<CancellationToken>());
        await configs.Received(1).SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Connect_reconnects_existing_disabled_config()
    {
        var existing = TelegramBotConfig.Create(TenantId, "oldtoken", "oldsecret", "oldbot", "en", [], DateTimeOffset.UtcNow);
        existing.Disable(DateTimeOffset.UtcNow);

        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.ValidateBotTokenAsync(default!, default).ReturnsForAnyArgs(new TelegramBotInfo(2, "newbot", "New Bot"));
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(TenantId, default).ReturnsForAnyArgs(existing);
        var handler = new ConnectTelegramBotHandler(botApi, configs, [], NullLogger<ConnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new ConnectTelegramBotCommand(TenantId, ValidToken, BaseUrl), default);

        Assert.True(result.Success);
        Assert.True(existing.IsEnabled);
        await configs.DidNotReceive().AddAsync(Arg.Any<TelegramBotConfig>(), Arg.Any<CancellationToken>());
        await configs.Received(1).SaveAsync(Arg.Any<CancellationToken>());
    }

    // ── DisconnectTelegramBotHandler ───────────────────────────────────────

    [Fact]
    public async Task Disconnect_returns_error_when_not_configured()
    {
        var botApi = Substitute.For<ITelegramBotApiPort>();
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(TenantId, default).ReturnsForAnyArgs((TelegramBotConfig?)null);
        var handler = new DisconnectTelegramBotHandler(botApi, configs, NullLogger<DisconnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new DisconnectTelegramBotCommand(TenantId), default);

        Assert.False(result.Success);
        Assert.Equal("telegram.bot.not_configured", result.Error);
    }

    [Fact]
    public async Task Disconnect_disables_config_even_when_deregister_fails()
    {
        var config = TelegramBotConfig.Create(TenantId, "tok", "sec", "bot:token", "en", [], DateTimeOffset.UtcNow);

        var botApi = Substitute.For<ITelegramBotApiPort>();
        botApi.DeregisterWebhookAsync(default!, default).ThrowsAsyncForAnyArgs(new Exception("unreachable"));
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(TenantId, default).ReturnsForAnyArgs(config);
        var handler = new DisconnectTelegramBotHandler(botApi, configs, NullLogger<DisconnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new DisconnectTelegramBotCommand(TenantId), default);

        Assert.True(result.Success);
        Assert.False(config.IsEnabled);
        await configs.Received(1).SaveAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Disconnect_succeeds_and_disables_config()
    {
        var config = TelegramBotConfig.Create(TenantId, "tok", "sec", "bot:token", "en", [], DateTimeOffset.UtcNow);

        var botApi = Substitute.For<ITelegramBotApiPort>();
        var configs = Substitute.For<ITelegramBotConfigRepository>();
        configs.FindByTenantAsync(TenantId, default).ReturnsForAnyArgs(config);
        var handler = new DisconnectTelegramBotHandler(botApi, configs, NullLogger<DisconnectTelegramBotHandler>.Instance);

        var result = await handler.HandleAsync(new DisconnectTelegramBotCommand(TenantId), default);

        Assert.True(result.Success);
        Assert.False(config.IsEnabled);
        await botApi.Received(1).DeregisterWebhookAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
