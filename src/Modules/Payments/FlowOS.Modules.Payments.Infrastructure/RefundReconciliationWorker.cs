// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// DEC-069-A (#3419) ruling #6 — resolves a refund attempt whose provider outcome came back Unknown.
// SettleRefundHandler never retries inline (a timeout is not a rejection), so something has to come back
// later and ask the provider what actually happened — the same "nothing reaped it, so it sat there
// forever" shape PaymentExpiryWorker exists to close for stale Pending charges (#3417); this is that
// worker's sibling for stuck Refund-kind attempts.
internal sealed class RefundReconciliationWorker : PeriodicWorker
{
    // How soon after an ambiguous outcome to first ask the provider's status endpoint. Short relative to
    // PaymentExpiryWorker's 24h TTL — an ambiguous refund result is a transient network/timeout condition,
    // not an abandoned checkout, so there is no reason to wait long before the first status check.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);

    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    // #10937 layer 7 (owner 22.11) — how long a provider may keep answering «unknown» before the host is asked to check the provider's cabinet and the sweep stops asking. A configuration value,
    // not a constant: Payments:Refunds:UnconfirmedAfterHours, 24 when absent.
    internal const string UnconfirmedAfterHoursKey = "Payments:Refunds:UnconfirmedAfterHours";
    internal const int DefaultUnconfirmedAfterHours = 24;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RefundReconciliationWorker> _logger;

    public RefundReconciliationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<RefundReconciliationWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    // A failed sweep must not kill the worker — PeriodicWorker logs it, records a failed tick, and the
    // next tick retries: the work is idempotent, an attempt still Unknown simply gets asked again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileStuckRefundsHandler>();

        // A zero or negative value would flag every unconfirmed attempt on its first sweep, before the provider has had any time to answer: it reads as «not configured», not as «at once».
        var configuredHours = _configuration.GetValue(UnconfirmedAfterHoursKey, DefaultUnconfirmedAfterHours);
        var unconfirmedAfter = TimeSpan.FromHours(configuredHours > 0 ? configuredHours : DefaultUnconfirmedAfterHours);
        var resolved = await handler
            .HandleAsync(new ReconcileStuckRefundsCommand(DateTimeOffset.UtcNow, Grace, UnconfirmedAfter: unconfirmedAfter), cancellationToken)
            .ConfigureAwait(false);

        if (resolved > 0)
            _logger.LogInformation("Resolved {Count} stuck refund attempt(s).", resolved);
    }
}
