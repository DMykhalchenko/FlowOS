// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Telegram.Infrastructure;

/// #5430 — <see cref="PlatformTelegramWebhookHealthCheck"/> is tagged "deep" only, and prod deliberately
/// never scrapes <c>/health/deep</c> (`deploy/flowos/prod/observability/prometheus.yml`), so a stalled
/// webhook was computed, rendered, and read by nothing. Adding it to `ready` was rejected — a degraded
/// Telegram door should not fail the whole readiness probe — so instead the check now runs on its own
/// clock and reports through the path prod already reads: a fresh Serilog Error line, caught by the
/// existing Loki `"@l":"Error"` rule (`grafana/provisioning/alerting/rules.yaml`). Throwing on a
/// non-Healthy result is deliberate: <see cref="PeriodicWorker"/> already logs the failing tick at Error
/// and marks the worker's own heartbeat degraded, so no separate logging plumbing is needed here.
/// <para>
/// Goes through <see cref="HealthCheckService"/> rather than injecting <see
/// cref="PlatformTelegramWebhookHealthCheck"/> directly: <c>AddCheck&lt;T&gt;</c> registers T only for
/// the health-check pipeline's own internal resolution, not for plain <c>GetService&lt;T&gt;</c> —
/// measured directly, since the failure mode (a DI resolution exception at host start) is silent about
/// the cause otherwise.
/// </para>
internal sealed class PlatformTelegramWebhookMonitorWorker : PeriodicWorker
{
    /// Comfortably shorter than <see cref="PlatformTelegramWebhookHealthCheck.RecentErrorWindow"/> so a
    /// stall is caught inside the window it is measured against, not once per window.
    internal static readonly TimeSpan MonitorInterval = TimeSpan.FromMinutes(3);

    /// #8006 — how many ticks in a row may find the Telegram call itself failing before that is reported. At the
    /// 3-minute <see cref="MonitorInterval"/> three is a fault sustained for six minutes, longer than the
    /// five-minute blips that opened incidents, while a real outage still alerts on the third tick.
    internal const int ConsecutiveApiErrorsBeforeAlert = 3;

    private readonly HealthCheckService _healthCheckService;
    private readonly IReleaseFlagGate _releaseFlags;
    private int _consecutiveApiErrors;

    public PlatformTelegramWebhookMonitorWorker(
        WorkerHeartbeatContext heartbeat,
        HealthCheckService healthCheckService,
        IReleaseFlagGate releaseFlags,
        ILogger<PlatformTelegramWebhookMonitorWorker> logger)
        : base(heartbeat, logger)
    {
        _healthCheckService = healthCheckService;
        _releaseFlags = releaseFlags;
    }

    protected override Task ExecuteTickAsync(CancellationToken cancellationToken)
        => RunTickAsync(cancellationToken);

    /// Same code the timer loop runs, exposed so a test can drive one tick directly rather than racing
    /// the base class's own timer (already covered generically by <c>PeriodicWorkerTests</c>).
    internal async Task RunTickAsync(CancellationToken cancellationToken)
    {
        // The platform bot is hidden (#9152): a token Telegram refuses is then not a failure of anything a person can reach.
        if (!_releaseFlags.IsEnabled(ReleaseFlags.AccountTelegramSignIn))
            return;

        var report = await _healthCheckService.CheckHealthAsync(
            registration => registration.Name == PlatformTelegramWebhookHealthCheck.CheckName,
            cancellationToken);

        if (!report.Entries.TryGetValue(PlatformTelegramWebhookHealthCheck.CheckName, out var entry))
            return; // Not registered in this composition (e.g. the platform bot module is absent).

        if (entry.Status == HealthStatus.Healthy)
        {
            _consecutiveApiErrors = 0;
            return;
        }

        var description = entry.Description ?? "Platform Telegram webhook health check is not healthy.";

        // #8006 — one failed getWebhookInfo call is a blip, not an incident: it opened an S2/P1 on 2026-10-11, -16
        // and -18, each gone within five minutes. Only the call failing is tolerated; "not registered", "different
        // URL" and a stalled delivery describe the webhook itself and still alert on the first tick.
        if (!entry.Data.TryGetValue(PlatformTelegramWebhookHealthCheck.ApiErrorDataKey, out var failure))
        {
            _consecutiveApiErrors = 0;
            throw new InvalidOperationException(description);
        }

        _consecutiveApiErrors++;
        if (_consecutiveApiErrors < ConsecutiveApiErrorsBeforeAlert)
            return;

        throw new InvalidOperationException(
            $"{description} — {_consecutiveApiErrors} consecutive failed Telegram calls, last: {failure}");
    }
}
