using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// DEC-069-A (#3419) ruling #6 — resolves a refund attempt whose provider outcome came back Unknown.
// SettleRefundHandler never retries inline (a timeout is not a rejection), so something has to come back
// later and ask the provider what actually happened — the same "nothing reaped it, so it sat there
// forever" shape PaymentExpiryWorker exists to close for stale Pending charges (#3417); this is that
// worker's sibling for stuck Refund-kind attempts.
internal sealed class RefundReconciliationWorker : BackgroundService
{
    // How soon after an ambiguous outcome to first ask the provider's status endpoint. Short relative to
    // PaymentExpiryWorker's 24h TTL — an ambiguous refund result is a transient network/timeout condition,
    // not an abandoned checkout, so there is no reason to wait long before the first status check.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<RefundReconciliationWorker> _logger;

    public RefundReconciliationWorker(IServiceScopeFactory scopeFactory, ILogger<RefundReconciliationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await SweepAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A failed sweep must not kill the worker: the next tick retries, and the work is
                // idempotent — an attempt still Unknown simply gets asked again.
                _logger.LogError(ex, "Refund reconciliation sweep failed; retrying on the next tick.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                return;
        }
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileStuckRefundsHandler>();

        var resolved = await handler
            .HandleAsync(new ReconcileStuckRefundsCommand(DateTimeOffset.UtcNow, Grace), cancellationToken)
            .ConfigureAwait(false);

        if (resolved > 0)
            _logger.LogInformation("Resolved {Count} stuck refund attempt(s).", resolved);
    }
}
