using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #3417 — THE THING THAT MOVES THE CLOCK for payments.
//
// Nothing reaped, timed out or reconciled a Pending payment, so Pending was an ABSORBING state: an
// abandoned checkout, a provider outage or a swallowed webhook left a row Pending forever. That is not
// merely untidy, because RotatePaymentProviderCredentialHandler refuses while ANY Pending payment exists
// tenant-wide (INV-PAY-012 — correct, and untouched by this change). In #3408 the two composed into a
// deadlock: the failed checkout stranded a row, the stranded row blocked the credential change, and the
// credential change was the only thing that would ever have let the payment complete.
//
// A sweep, not a lazy check when someone next opens the payments screen: the row that blocks a studio is
// precisely the one nobody is looking at.
internal sealed class PaymentExpiryWorker : BackgroundService
{
    // How long a payment may stay Pending before it is presumed abandoned.
    //
    // It has to clear the longest window in which a callback could still legitimately be in flight.
    // Monobank is the only provider that bounds it for us — MonobankApiClient sends validity = 3600, so its
    // invoice is dead at the provider after an hour — while LiqPay sends no expiry at all and its checkout
    // page has no window we control. 24h is a full day past the one hard provider limit and far beyond any
    // real checkout session, while still bounding a stranded row's damage to a day instead of forever.
    //
    // Getting this wrong is cheap in one direction only, which is why it is set generously: expiring too
    // EARLY is recoverable (a late callback still settles the row — Payment.IsSettleable), expiring too
    // late merely prolongs the block this worker exists to end.
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);

    // Frequent relative to nothing in particular — the TTL does the deciding, this only bounds how long a
    // row stays stale after it crosses it. Cheap: one indexed query (ix_payments_status_created_at) that
    // returns nothing almost every time it runs.
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

    // #3832 / owner ruling on #3845 — how long a REFUSED attempt is left alone before it stops being worth
    // waiting on. Deliberately shorter than Ttl and of the same order of magnitude the ruling asked for:
    // the two windows answer different questions. Ttl waits out a callback that might still be in flight
    // for a client who has gone quiet; this waits out a client who was just told "declined" and is looking
    // for another card. Its cost is asymmetric the other way round from Ttl's — too SHORT takes the seat
    // from someone actively trying to pay, too long merely holds a seat a while longer — so it is set to
    // roughly a checkout session rather than to a provider's limit.
    private static readonly TimeSpan FailureGrace = TimeSpan.FromMinutes(30);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentExpiryWorker> _logger;

    public PaymentExpiryWorker(IServiceScopeFactory scopeFactory, ILogger<PaymentExpiryWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);

        // Sweeps immediately, before the first tick: a deploy is exactly when a backlog left by an outage
        // should drain, and waiting a quarter of an hour to start would leave rows stranded that are
        // already days past their window.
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
                // A failed sweep must not kill the worker: the next tick is a full retry, and the work is
                // idempotent — a row that is still in flight simply has not crossed the TTL yet.
                _logger.LogError(ex, "Payment expiry sweep failed; retrying on the next tick.");
            }

            if (!await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
                return;
        }
    }

    private async Task SweepAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ExpireStalePaymentsHandler>();

        var expired = await handler
            .HandleAsync(new ExpireStalePaymentsCommand(DateTimeOffset.UtcNow, Ttl), cancellationToken)
            .ConfigureAwait(false);

        if (expired > 0)
            _logger.LogInformation("Expired {Count} payment(s) still Pending after {Ttl}.", expired, Ttl);

        // Same scope and same tick as the expiry sweep: both answer "this attempt is over, act on what it
        // was FOR", and a second worker would be a second thing to forget to register.
        var lapsed = await scope.ServiceProvider
            .GetRequiredService<LapseFailedPaymentsHandler>()
            .HandleAsync(new LapseFailedPaymentsCommand(DateTimeOffset.UtcNow, FailureGrace), cancellationToken)
            .ConfigureAwait(false);

        if (lapsed > 0)
            _logger.LogInformation(
                "Lapsed {Count} refused payment(s) left unretried for {Grace}.", lapsed, FailureGrace);
    }
}
