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

    // #5073 — the OTHER edge of the same window: how old a Pending charge may get before this sweep stops
    // asking about it at all. It exists because every row here costs an outbound call and the batch is
    // OrderBy(CreatedAt).Take(50), so a row whose call fails on every tick keeps its slot forever and
    // queues younger rows behind it.
    //
    // Named coupling, deliberately, and the residual dependency DoD item 2 asks for: what USED to end
    // such a row was PaymentExpiryWorker's Ttl (24h) flipping it out of Pending and thus out of this
    // sweep's filter. This is set DELIBERATELY LONGER than that Ttl, not equal to it. Equal was the first
    // attempt and it was wrong: the two workers run on independent, unsynchronised 15-minute timers, so a
    // row reaching 24h leaves THIS sweep at once while the expiry worker only reaps it on its own next
    // tick — and in that gap a row that used to get one more status query no longer gets it. That is not
    // hypothetical damage: the row this sweep exists for is a paid invoice whose callback was lost, and
    // losing its last query settles it Expired with the client's money taken. The margin is two of that
    // worker's sweep intervals — 30 minutes — so what actually removes a row here is the reaper having
    // done its job, never this bound racing it. Written as a literal rather than as
    // `2 * PaymentExpiryWorker.SweepInterval`: that would be a second compiled coupling to the very file
    // this issue is decoupling from, and as a `static readonly` referring to a field declared BELOW it,
    // the first draft of this line silently evaluated the interval as TimeSpan.Zero.
    //
    // Still this worker's OWN constant rather than a reference to PaymentExpiryWorker.Ttl, which is the
    // point of #5073: changing that Ttl for its own unrelated reasons alters when a row is presumed
    // abandoned without silently also deciding how long this sweep chases it. The relationship is stated
    // in both files instead of compiled in — if the two are ever meant to diverge, that is a decision to
    // take in both, not a side effect in neither.
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(24) + TimeSpan.FromMinutes(30);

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
            .HandleAsync(new ReconcileMonobankInvoicesCommand(DateTimeOffset.UtcNow, Grace, MaxAge), cancellationToken)
            .ConfigureAwait(false);

        if (settled > 0)
            _logger.LogInformation(
                "Settled {Count} monobank payment(s) against the provider's own invoice status.", settled);

        // #5887 — same tick, same worker: a queued callback is retried every 15 minutes until its
        // payee's credential resolves or MaxAge gives up on it. Reuses this worker's own MaxAge
        // rather than a fresh constant — no stronger justification was found for a different bound
        // than "however long this sweep already chases a stuck Payment row", and a queued callback's
        // payment row is itself one of the rows that constant already governs.
        var replayed = await handler
            .HandleReplayAsync(new ReplayQueuedMonobankCallbacksCommand(DateTimeOffset.UtcNow, MaxAge), cancellationToken)
            .ConfigureAwait(false);

        if (replayed > 0)
            _logger.LogInformation(
                "Replayed {Count} queued monobank callback(s) after their payee's credential resolved again.", replayed);
    }
}
