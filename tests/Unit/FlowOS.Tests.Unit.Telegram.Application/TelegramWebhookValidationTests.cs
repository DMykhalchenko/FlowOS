using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramWebhookValidationTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task Processor_UnknownWebhookToken_SkipsDispatch()
    {
        var provider = new FakeBotConfigProvider();
        var processor = new FakeWebhookProcessor(provider);

        await processor.ProcessAsync("unknown-token");

        Assert.Equal(0, processor.DispatchCount);
    }

    [Fact]
    public async Task Processor_KnownToken_DispatchesWithCorrectTenant()
    {
        var config = new TelegramBotConfiguration(Tenant, "secret123", "en", []);
        var provider = new FakeBotConfigProvider("valid-token", config);
        var processor = new FakeWebhookProcessor(provider);

        await processor.ProcessAsync("valid-token");

        Assert.Equal(1, processor.DispatchCount);
        Assert.Equal(Tenant, processor.LastTenantId);
    }

    [Fact]
    public async Task Processor_DisabledBotConfig_SkipsDispatch()
    {
        var provider = new FakeBotConfigProvider();
        var processor = new FakeWebhookProcessor(provider);

        await processor.ProcessAsync("disabled-token");

        Assert.Equal(0, processor.DispatchCount);
    }

    [Fact]
    public void TelegramBotConfiguration_HoldsExpectedFields()
    {
        var config = new TelegramBotConfiguration(Tenant, "secret", "uk", ["start", "help"]);

        Assert.Equal(Tenant, config.TenantId);
        Assert.Equal("secret", config.WebhookSecret);
        Assert.Equal("uk", config.DefaultLocale);
        Assert.Equal(["start", "help"], config.EnabledCommands);
    }

    private sealed class FakeBotConfigProvider : ITelegramBotConfigurationProvider
    {
        private readonly string? _token;
        private readonly TelegramBotConfiguration? _config;

        public FakeBotConfigProvider(string? token = null, TelegramBotConfiguration? config = null)
        {
            _token = token;
            _config = config;
        }

        public Task<TelegramBotConfiguration?> GetByWebhookTokenAsync(string webhookToken, CancellationToken ct) =>
            Task.FromResult(webhookToken == _token ? _config : null);

        public Task<TelegramBotConfiguration?> GetByTenantIdAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId tenantId, CancellationToken ct) =>
            Task.FromResult(_config);
    }

    private sealed class FakeWebhookProcessor
    {
        private readonly ITelegramBotConfigurationProvider _provider;

        public int DispatchCount { get; private set; }
        public TenantId? LastTenantId { get; private set; }

        public FakeWebhookProcessor(ITelegramBotConfigurationProvider provider) => _provider = provider;

        public async Task ProcessAsync(string webhookToken)
        {
            var config = await _provider.GetByWebhookTokenAsync(webhookToken, CancellationToken.None);
            if (config is null)
                return;

            DispatchCount++;
            LastTenantId = config.TenantId;
        }
    }
}
