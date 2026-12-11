// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Infrastructure;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Platform;

/// <summary>
/// «Перевірити зʼєднання» of the platform Telegram bot (DEC-321, #7585 layer 4): the webhook health check the stand already runs, asked by
/// name — getWebhookInfo, its address against this stand's, and a stalled queue. Here, not in the Platform module, because the bot belongs to
/// the Telegram module, which that one does not see. The check holds getWebhookInfo for 60 s, so an answer can be up to a minute old. Its
/// description is not passed on: only the outcome reaches the page.
/// </summary>
public sealed class TelegramConnectionProbe : IProviderConnectionProbe
{
    private readonly HealthCheckService _health;
    private readonly IOptions<PlatformTelegramBotOptions> _options;

    public TelegramConnectionProbe(HealthCheckService health, IOptions<PlatformTelegramBotOptions> options)
    {
        _health = health;
        _options = options;
    }

    public ConnectionCheckTarget Target => ConnectionCheckTarget.Telegram;

    public async Task<ConnectionCheckResult> ProbeAsync(CancellationToken cancellationToken)
    {
        // The health check calls an unconfigured bot Healthy (nothing to watch); for the page it is «не налаштовано», not «працює».
        if (!_options.Value.IsConfigured)
            return ConnectionCheckResult.NotConfigured;

        var report = await _health.CheckHealthAsync(c => c.Name == PlatformTelegramWebhookHealthCheck.CheckName, cancellationToken).ConfigureAwait(false);
        if (!report.Entries.TryGetValue(PlatformTelegramWebhookHealthCheck.CheckName, out var entry))
            return ConnectionCheckResult.NotConfigured;

        return new ConnectionCheckResult(entry.Status == HealthStatus.Healthy ? ConnectionCheckOutcome.Ok : ConnectionCheckOutcome.Failing);
    }
}
