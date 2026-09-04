// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Workers;
using FlowOS.Modules.Payments.Application.Commands;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure;

// #5053 — asks monobank what actually happened to an invoice nobody told us about. Sibling of
// RefundReconciliationWorker (DEC-069-A), and the charge-side answer to the same question it exists for:
// something has to come back later and ask the provider, because the two cases here produce no callback
// at all — an `expired` invoice, which the Acquiring doc says is never delivered by webhook, and a
// callback swallowed after monobank's three delivery attempts.
//
// Separate from PaymentExpiryWorker deliberately, though both sweep Pending rows: that worker's three
// sweeps are all LOCAL-clock judgements over rows already in hand, while this one makes an outbound,
// per-row, per-payee-credential HTTP call. Folding a network sweep into the worker whose sweeps must stay
// cheap enough to run every 15 minutes over every tenant would couple their failure modes for nothing.
internal sealed class MonobankInvoiceReconciliationWorker : PeriodicWorker
{
    // How long a Pending monobank charge is left alone before its status is worth asking about.
    //
    // Set just past the invoice's own life rather than to a round number: MonobankApiClient sends
    // validity = 3600, so at 70 minutes the provider's answer is TERMINAL by construction — a row still
    // Pending here has either been paid (a callback we lost) or has expired at monobank (a callback that
    // by documented design never comes). Asking sooner would mostly ask about clients still on the
    // payment page, and their answer would be the `created`/`hold` this handler cannot act on anyway.
    //
    // The cost is asymmetric the way PaymentExpiryWorker's Ttl is, but in the opposite direction, which
    // is why this one is tight where that one is generous: too EARLY here costs a wasted read-only GET,
    // too LATE leaves a settled payment looking abandoned and holds INV-PAY-012's credential block shut.
    private static readonly TimeSpan Grace = TimeSpan.FromMinutes(70);

    internal static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(15);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<MonobankInvoiceReconciliationWorker> _logger;

    public MonobankInvoiceReconciliationWorker(
        WorkerHeartbeatContext heartbeat,
        IServiceScopeFactory scopeFactory,
        ILogger<MonobankInvoiceReconciliationWorker> logger)
        : base(heartbeat, logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // A failed sweep must not kill the worker — PeriodicWorker logs it, records a failed tick, and the
    // next tick retries: the work is idempotent, because the status query is read-only and a row that is
    // still Pending simply gets asked again.
    protected override async Task ExecuteTickAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ReconcileMonobankInvoicesHandler>();

        var settled = await handler
            .HandleAsync(new ReconcileMonobankInvoicesCommand(DateTimeOffset.UtcNow, Grace), cancellationToken)
            .ConfigureAwait(false);

        if (settled > 0)
            _logger.LogInformation(
                "Settled {Count} monobank payment(s) against the provider's own invoice status.", settled);
    }
}
