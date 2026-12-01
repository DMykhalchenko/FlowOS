// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #10937 B6 — retries every queued LiqPay callback (QueuedLiqPayCallback) until its payee's credential resolves or MaxAge gives up on it. The twin of the replay half of
// MonobankInvoiceReconciliationWorker, in its own worker: unlike Monobank there is no status query to run beside it, so nothing else shares its tick.
internal sealed class LiqPayCallbackReplayWorker : PeriodicWorker
{
    // The same bound the Monobank replay uses (24 h, the payment-expiry TTL, plus 30 minutes so the reaper has always acted first): a queued callback's payment row is itself governed by that TTL.
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<LiqPayCallbackReplayWorker> _logger;

    public LiqPayCallbackReplayWorker(
        WorkerHeartbeatContext heartbeat, IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<LiqPayCallbackReplayWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReplayQueuedLiqPayCallbacksHandler>();

        var replayed = await handler
            .HandleAsync(new ReplayQueuedLiqPayCallbacksCommand(_clock.GetUtcNow(), MaxAge), cancellationToken)
            .ConfigureAwait(false);

        if (replayed > 0)
            _logger.LogInformation("Replayed {Count} queued LiqPay callback(s) after their payee's credential resolved again.", replayed);
    }
}
