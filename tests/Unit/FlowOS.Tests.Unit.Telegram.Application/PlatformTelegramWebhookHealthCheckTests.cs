using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class PlatformTelegramWebhookHealthCheckTests : IDisposable
{
    private const string BotToken = "123:platform-bot";
    private const string ExpectedUrl = "https://flowos.in.ua/telegram/platform-webhook/abc123";

    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());

    private PlatformTelegramWebhookHealthCheck BuildCheck(Func<string, ITelegramBotClient> factory)
        => new(null!, null!, _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance, factory);

    private static IConfiguration ConfigurationWithBaseUrl(string? baseUrl)
    {
        var configuration = new ConfigurationManager();
        if (baseUrl is not null)
            configuration["Telegram:WebhookBaseUrl"] = baseUrl;
        return configuration;
    }

    [Fact]
    public async Task Returns_Degraded_when_webhook_not_registered()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = string.Empty });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
    }

    [Fact]
    public async Task Returns_Degraded_when_registered_url_points_at_another_stand()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = "https://staging.flowos.in.ua/telegram/platform-webhook/abc123" });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
        Assert.Contains("staging.flowos.in.ua", result.Description);
    }

    [Fact]
    public async Task Returns_Healthy_when_registered_url_matches_expected()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = ExpectedUrl });

        var check = BuildCheck(_ => botClient);

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Returns_Degraded_when_the_bot_api_call_fails()
    {
        var check = BuildCheck(_ => throw new InvalidOperationException("bot api unreachable"));

        var result = await check.CheckAsync(BotToken, ExpectedUrl, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.Contains(ExpectedUrl, result.Description);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Healthy_when_platform_bot_not_configured()
    {
        var options = Options.Create(new PlatformTelegramBotOptions());
        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl(null), _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance,
            _ => throw new InvalidOperationException("should not be called"));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Degraded_when_webhook_base_url_is_unset()
    {
        var options = Options.Create(new PlatformTelegramBotOptions
        {
            BotToken = BotToken,
            WebhookToken = "abc123",
            WebhookSecret = "secret",
            BotUsername = "flowos_bot",
        });
        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl(null), _cache, NullLogger<PlatformTelegramWebhookHealthCheck>.Instance,
            _ => throw new InvalidOperationException("should not be called"));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task CheckHealthAsync_Returns_Healthy_when_registered_url_matches_expected()
    {
        var options = Options.Create(new PlatformTelegramBotOptions
        {
            BotToken = BotToken,
            WebhookToken = "abc123",
            WebhookSecret = "secret",
            BotUsername = "flowos_bot",
        });
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = ExpectedUrl });

        var check = new PlatformTelegramWebhookHealthCheck(
            options, ConfigurationWithBaseUrl("https://flowos.in.ua"), _cache,
            NullLogger<PlatformTelegramWebhookHealthCheck>.Instance, _ => botClient);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    public void Dispose() => _cache.Dispose();
}
