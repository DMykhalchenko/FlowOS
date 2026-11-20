// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6409 — the lost-callback half of monobank Tap-to-Phone, and the T2P sibling of ReconcileMonobankInvoicesCommand
// (#5053). A T2P payment settles only on monobank's status read (INV-PAY-023), and the callback is the only thing
// that prompts that read: a callback that never arrives — the operator's phone offline, «Термінал by mono» closed
// before it reported, monobank's delivery given up — left the row Pending until PaymentExpiryWorker's 24h
// presumption, holding INV-PAY-012's credential block and the desk's next attempt (#6408's retry window refuses a
// young live attempt, and nothing else asks about an old one until the operator taps again).
//
// Every row is asked through ConfirmTerminalChargeHandler — the one path that reads the bank — so the sweep, the
// callback and the operator's retry cannot drift apart on what a status means. The one decision this sweep adds is
// what a PERSISTENT 404 means: monobank answers 404 for an id it has never seen, and an id FlowOS minted but the
// operator never opened in the terminal app is exactly that. Past `NotFoundExpiry` the attempt is presumed never
// started and moves to INV-PAY-016's Expired — a presumption, not a failure, so a success monobank reports for it
// later (a very late first sync from the operator's phone) still settles it: ConfirmTerminalChargeHandler asks about
// Expired rows too, and an order that was meanwhile paid by a second attempt reads over-settled rather than hiding
// the money (GetOverSettledOrdersByPayeeQuery). A `pending` answer is never expired here — the bank says the
// operation exists — and is left to the 24h reaper.
//
// The windows are the caller's, as in the sibling sweeps: the domain has no opinion on how long a tap may take.
// `Grace` skips attempts the operator may still be tapping; `MaxAge` bounds a row whose read fails on every tick
// (a disconnected credential) so it cannot hold a batch slot forever (#5073's shape).
//
// TWO batches, split at `RecentHorizon`, because oldest-first alone starves exactly the row this sweep exists for.
// A row monobank keeps calling `pending`, or whose read is inconclusive on every tick, is left Pending — returned
// normally, so the per-row catch does not help — and stays at the head of an OrderBy(CreatedAt) batch for up to
// MaxAge. The invoice sweep can live with that (it asks only after a 70-minute validity window, when answers are
// final); a per-minute desk sweep cannot: BatchSize such rows would silence every fresh lost callback for a day.
// So the recent attempts — the ones a client may still be standing at the desk for — get a batch of their own that
// older rows can never occupy, and the older ones share a second batch among themselves.
public sealed record ReconcileTerminalChargesCommand(
    DateTimeOffset Now, TimeSpan Grace, TimeSpan NotFoundExpiry, TimeSpan RecentHorizon, TimeSpan MaxAge, int BatchSize = 15)
{
    // Adjacent TimeSpans that compile in any order; an inverted window matches nothing or expires on the first
    // 404, and either looks exactly like a quiet sweep. Refused at construction, as ReconcileMonobankInvoicesCommand does.
    public TimeSpan NotFoundExpiry { get; } = NotFoundExpiry > Grace
        ? NotFoundExpiry
        : throw new ArgumentOutOfRangeException(nameof(NotFoundExpiry), NotFoundExpiry, $"NotFoundExpiry must be greater than Grace ({Grace}).");

    // Past the 404 expiry, so a never-started attempt is always decided inside the batch nothing older can crowd.
    public TimeSpan RecentHorizon { get; } = RecentHorizon > NotFoundExpiry
        ? RecentHorizon
        : throw new ArgumentOutOfRangeException(nameof(RecentHorizon), RecentHorizon, $"RecentHorizon must be greater than NotFoundExpiry ({NotFoundExpiry}).");

    public TimeSpan MaxAge { get; } = MaxAge > RecentHorizon
        ? MaxAge
        : throw new ArgumentOutOfRangeException(nameof(MaxAge), MaxAge, $"MaxAge must be greater than RecentHorizon ({RecentHorizon}).");
}

// #10937 L5 — `Settled` is money that landed (Completed); `Failed` is a charge the bank declined or never completed, which the sweep also resolves but which settles nothing: counting it as settled made the
// log say «settled 1» for a declined payment.
public sealed record TerminalChargesReconciled(int Settled, int Expired, int Failed = 0);

public sealed class ReconcileTerminalChargesHandler
{
    private readonly IPaymentRepository _payments;
    private readonly ConfirmTerminalChargeHandler _confirm;
    private readonly ILogger<ReconcileTerminalChargesHandler> _logger;

    public ReconcileTerminalChargesHandler(
        IPaymentRepository payments, ConfirmTerminalChargeHandler confirm, ILogger<ReconcileTerminalChargesHandler> logger)
    {
        _payments = payments;
        _confirm = confirm;
        _logger = logger;
    }

    public async Task<TerminalChargesReconciled> HandleAsync(ReconcileTerminalChargesCommand command, CancellationToken cancellationToken)
    {
        var recent = await _payments
            .GetStuckTerminalChargesAsync(command.Now - command.Grace, command.Now - command.RecentHorizon, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);
        var older = await _payments
            .GetStuckTerminalChargesAsync(command.Now - command.RecentHorizon, command.Now - command.MaxAge, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        var settled = 0;
        var expired = 0;
        var failed = 0;

        foreach (var payment in recent.Concat(older))
        {
            // Every row isolated, as in ReconcileMonobankInvoicesHandler: each batch is oldest-first, so a row that
            // throws on every tick would otherwise stay at its head and starve every younger row behind it.
            try
            {
                // The row carries its own tenant, and the read is authenticated with that tenant's token.
                var outcome = await _confirm
                    .HandleAsync(new ConfirmTerminalChargeCommand(payment.TenantId, payment.Id), cancellationToken)
                    .ConfigureAwait(false);

                switch (outcome)
                {
                    case TerminalChargeOutcome.Completed:
                        settled++;
                        break;
                    case TerminalChargeOutcome.Failed:
                        failed++;
                        break;
                    case TerminalChargeOutcome.NotFound when command.Now - payment.CreatedAt >= command.NotFoundExpiry:
                        if (await ExpireNeverStartedAsync(payment, command.Now, cancellationToken).ConfigureAwait(false))
                            expired++;
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "T2P reconciliation failed for payment {PaymentId}; left for the next sweep.", payment.Id);
            }
        }

        return new TerminalChargesReconciled(settled, expired, failed);
    }

    private async Task<bool> ExpireNeverStartedAsync(Payment payment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        payment.Expire(now);

        if (await _payments.TrySaveConcurrentlyAsync(payment, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogInformation(
                "T2P payment {PaymentId} is still unknown to monobank {Age:g} after it was opened; expired as never started.",
                payment.Id, now - payment.CreatedAt);
            return true;
        }

        // An expiry is a presumption: losing the race means an authoritative writer (the callback's status read,
        // the operator's retry) moved the row in between, and its answer stands. Not retried.
        _logger.LogInformation("T2P payment {PaymentId} was settled by another writer while the sweep held it; left as settled.", payment.Id);
        return false;
    }
}
