using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramWebhookHealthCheckTests : IDisposable
{
    private readonly IMemoryCache _cache = new MemoryCache(new MemoryCacheOptions());
    private readonly TelegramDbContext _db;

    public TelegramWebhookHealthCheckTests()
    {
        // Minimal DbContext for DI — health check logic under test uses CheckConfigsAsync, not the real DB path.
        var sp = new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();
        var opts = new DbContextOptionsBuilder<TelegramDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .UseInternalServiceProvider(sp)
            .Options;
        _db = new TelegramDbContext(opts);
    }

    private TelegramWebhookHealthCheck BuildCheck(Func<string, ITelegramBotClient> factory)
        => new(_db, _cache, NullLogger<TelegramWebhookHealthCheck>.Instance, factory);

    private static HealthCheckContext MakeContext(IHealthCheck check)
        => new() { Registration = new HealthCheckRegistration("telegram-webhook", check, null, null) };

    private static TelegramBotConfig MakeConfig(string suffix = "")
    {
        var tenantId = new TenantId(Guid.NewGuid());
        return TelegramBotConfig.Create(
            tenantId, $"wh-token{suffix}", $"wh-secret{suffix}", $"123:bot{suffix}", "en", [], DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task Returns_Degraded_when_webhook_not_registered()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = string.Empty });

        var check = BuildCheck(_ => botClient);
        var configs = new List<TelegramBotConfig> { MakeConfig() };

        var result = await check.CheckConfigsAsync(configs, default);

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task Returns_Healthy_when_webhook_registered()
    {
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<WebhookInfo>(Arg.Any<IRequest<WebhookInfo>>(), Arg.Any<CancellationToken>())
            .Returns(new WebhookInfo { Url = "https://example.com/webhook" });

        var check = BuildCheck(_ => botClient);
        var configs = new List<TelegramBotConfig> { MakeConfig() };

        var result = await check.CheckConfigsAsync(configs, default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task Returns_Healthy_with_empty_config_list()
    {
        var check = BuildCheck(_ => throw new InvalidOperationException("should not be called"));

        var result = await check.CheckConfigsAsync([], default);

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    public void Dispose()
    {
        _db.Dispose();
        _cache.Dispose();
    }
}
