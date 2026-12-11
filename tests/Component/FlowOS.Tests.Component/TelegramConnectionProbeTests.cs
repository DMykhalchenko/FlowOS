// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.Web.Platform;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-321 (#7585 layer 4) — the platform bot's «Перевірити зʼєднання» is the stand's own webhook health check, asked by name through the real
// HealthCheckService; an unconfigured bot is «не налаштовано» although that check calls it healthy.
public sealed class TelegramConnectionProbeTests
{
    [Theory]
    [InlineData(HealthStatus.Healthy, ConnectionCheckOutcome.Ok)]
    [InlineData(HealthStatus.Degraded, ConnectionCheckOutcome.Failing)]
    [InlineData(HealthStatus.Unhealthy, ConnectionCheckOutcome.Failing)]
    public async Task TheWebhookCheck_DecidesTheOutcome(HealthStatus status, ConnectionCheckOutcome expected)
    {
        var (probe, other) = Probe(status, configured: true);

        var result = await probe.ProbeAsync(CancellationToken.None);

        Assert.Equal(new ConnectionCheckResult(expected), result);
        Assert.Equal(0, other.Runs); // only the webhook check is run, not the stand's whole health report
    }

    [Fact]
    public async Task AnUnconfiguredBot_IsNotConfigured_AndRunsNoCheck()
    {
        var (probe, _) = Probe(HealthStatus.Healthy, configured: false);

        var result = await probe.ProbeAsync(CancellationToken.None);

        Assert.Equal(ConnectionCheckOutcome.NotConfigured, result.Outcome);
    }

    private static (TelegramConnectionProbe Probe, CountingCheck Other) Probe(HealthStatus status, bool configured)
    {
        var other = new CountingCheck(HealthStatus.Unhealthy);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHealthChecks()
            .AddCheck(PlatformTelegramWebhookHealthCheck.CheckName, new CountingCheck(status))
            .AddCheck("database", other);
        var provider = services.BuildServiceProvider();
        var options = configured
            ? new PlatformTelegramBotOptions { BotToken = "t", WebhookToken = "w", WebhookSecret = "s", BotUsername = "flowos_bot" }
            : new PlatformTelegramBotOptions();
        return (new TelegramConnectionProbe(provider.GetRequiredService<HealthCheckService>(), Options.Create(options)), other);
    }

    private sealed class CountingCheck(HealthStatus status) : IHealthCheck
    {
        public int Runs { get; private set; }

        public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            Runs++;
            return Task.FromResult(new HealthCheckResult(status));
        }
    }
}
