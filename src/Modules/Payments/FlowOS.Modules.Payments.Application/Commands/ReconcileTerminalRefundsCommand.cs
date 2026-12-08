// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6425 — the Refund-kind sibling of ReconcileTerminalChargesCommand (#6409): a lost callback on a monobank
// Tap-to-Phone REFUND is asked about the same way, through ConfirmMonobankTerminalRefundHandler, the one
// path a refund attempt settles on (INV-PAY-023/024). Kept as its own command rather than a Kind parameter
// widening the charge sweep because the two ask through different handlers (ConfirmTerminalChargeHandler
// vs ConfirmMonobankTerminalRefundHandler) and there is no shared caller to widen for.
// #12401 — `UnconfirmedAfter`: as on the online rails (#10937 layer 7), how long an attempt the bank does not settle is asked about before it is flagged for the host.
public sealed record ReconcileTerminalRefundsCommand(
    DateTimeOffset Now, TimeSpan Grace, TimeSpan NotFoundExpiry, TimeSpan RecentHorizon, TimeSpan MaxAge, int BatchSize = 15, TimeSpan? UnconfirmedAfter = null)
{
    public TimeSpan NotFoundExpiry { get; } = NotFoundExpiry > Grace
        ? NotFoundExpiry
        : throw new ArgumentOutOfRangeException(nameof(NotFoundExpiry), NotFoundExpiry, $"NotFoundExpiry must be greater than Grace ({Grace}).");

    public TimeSpan RecentHorizon { get; } = RecentHorizon > NotFoundExpiry
        ? RecentHorizon
        : throw new ArgumentOutOfRangeException(nameof(RecentHorizon), RecentHorizon, $"RecentHorizon must be greater than NotFoundExpiry ({NotFoundExpiry}).");

    public TimeSpan MaxAge { get; } = MaxAge > RecentHorizon
        ? MaxAge
        : throw new ArgumentOutOfRangeException(nameof(MaxAge), MaxAge, $"MaxAge must be greater than RecentHorizon ({RecentHorizon}).");
}

public sealed record TerminalRefundsReconciled(int Settled, int Failed);

public sealed class ReconcileTerminalRefundsHandler
{
    private readonly IPaymentRepository _payments;
    private readonly ConfirmMonobankTerminalRefundHandler _confirm;
    private readonly ILogger<ReconcileTerminalRefundsHandler> _logger;

    public ReconcileTerminalRefundsHandler(
        IPaymentRepository payments, ConfirmMonobankTerminalRefundHandler confirm, ILogger<ReconcileTerminalRefundsHandler> logger)
    {
        _payments = payments;
        _confirm = confirm;
        _logger = logger;
    }

    public async Task<TerminalRefundsReconciled> HandleAsync(ReconcileTerminalRefundsCommand command, CancellationToken cancellationToken)
    {
        var recent = await _payments
            .GetStuckTerminalRefundsAsync(command.Now - command.Grace, command.Now - command.RecentHorizon, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);
        var older = await _payments
            .GetStuckTerminalRefundsAsync(command.Now - command.RecentHorizon, command.Now - command.MaxAge, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        // #12401 — an attempt older than MaxAge fell out of both bands with nobody to ask or flag it. With a limit set it is read once more here, until it is settled or flagged.
        var overdue = command.UnconfirmedAfter is null
            ? []
            : await _payments
                .GetStuckTerminalRefundsAsync(command.Now - command.MaxAge, DateTimeOffset.MinValue, command.BatchSize, cancellationToken)
                .ConfigureAwait(false);

        var settled = 0;
        var failed = 0;

        foreach (var attempt in recent.Concat(older).Concat(overdue))
        {
            // Every row isolated, same as ReconcileTerminalChargesHandler: a row that throws on every tick
            // must not starve every younger row behind it in an oldest-first batch.
            try
            {
                var outcome = await _confirm
                    .HandleAsync(new ConfirmMonobankTerminalRefundCommand(attempt.TenantId, attempt.Id), cancellationToken)
                    .ConfigureAwait(false);

                switch (outcome)
                {
                    case TerminalRefundOutcome.Completed:
                        settled++;
                        break;
                    case TerminalRefundOutcome.Failed:
                        failed++;
                        break;
                    // #10905 — a refund attempt monobank has never seen means the operator never opened the link. There is no Expired for a Refund-kind
                    // row (an expired refund attempt freed the order's pending-refund slot while its outcome was unknown, H3), and until H3 the 24 h
                    // expiry sweep was what ended this: with nothing to end it the attempt held the slot, and every new refund of the charge answered
                    // payment.refund_already_pending. So past NotFoundExpiry the attempt is closed as RefundFailed with a code of its own; the original charge
                    // stays RefundOwed for a fresh attempt. A later callback that says the bank DID make the refund is caught by the confirm handler (PaidAfterClosed).
                    // #12415 — not one the bank has already reported made: «not found» later does not take that back, and closing it would free the slot for a second refund.
                    case TerminalRefundOutcome.NotFound when command.Now - attempt.CreatedAt >= command.NotFoundExpiry
                        && !attempt.RefundSuccessWithoutAmount && attempt.ReportedRefundKopecks is null:
                        if (await RejectNeverOpenedAsync(attempt, command.Now, cancellationToken).ConfigureAwait(false))
                            failed++;
                        break;
                    // #12401 — no answer that settles it, for as long as the limit allows: the host is asked to look in the bank's cabinet. The attempt stays Pending and keeps
                    // the charge's refund slot, because the money may already have left; a later callback can still settle it.
                    case TerminalRefundOutcome.Pending or TerminalRefundOutcome.AmountDiffers or TerminalRefundOutcome.Inconclusive or TerminalRefundOutcome.NotFound
                        when attempt.RefundUnconfirmedAt is null && command.UnconfirmedAfter is { } limit && command.Now - attempt.CreatedAt >= limit:
                        await FlagUnconfirmedAsync(attempt, command.Now, cancellationToken).ConfigureAwait(false);
                        break;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "T2P refund reconciliation failed for attempt {PaymentId}; left for the next sweep.", attempt.Id);

                // #12415 — a read that throws every time is no answer either. Only a row still open as we read it: one this tick had already moved before the throw is left to the next read.
                if (!cancellationToken.IsCancellationRequested && attempt.Status is PaymentStatus.Pending && attempt.RefundUnconfirmedAt is null
                    && command.UnconfirmedAfter is { } limit && command.Now - attempt.CreatedAt >= limit)
                    await TryFlagUnconfirmedAsync(attempt, command.Now, cancellationToken).ConfigureAwait(false);
            }
        }

        return new TerminalRefundsReconciled(settled, failed);
    }

    // Inside the loop's catch: a flag that cannot be written either must not abandon the rows behind this one.
    private async Task TryFlagUnconfirmedAsync(Payment attempt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await FlagUnconfirmedAsync(attempt, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "T2P refund attempt {PaymentId} could not be flagged as unconfirmed; left for the next sweep.", attempt.Id);
            _payments.DiscardUnsaved();
        }
    }

    private async Task FlagUnconfirmedAsync(Payment attempt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        attempt.MarkRefundUnconfirmed(now);

        // A lost race means a callback or the operator's return moved the row: nothing to flag, the next sweep reads its new state.
        if (await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
            _logger.LogWarning(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was not confirmed by the bank within the configured time: flagged for the host.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, attempt.TenantId.Value);
    }

    private async Task<bool> RejectNeverOpenedAsync(Payment attempt, DateTimeOffset now, CancellationToken cancellationToken)
    {
        attempt.MarkRefundRejected(ConfirmMonobankTerminalRefundHandler.NeverOpenedCode, now);

        if (await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
        {
            _logger.LogWarning(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) closed as never opened: the bank has had no record of it for {Age}; "
                + "the charge stays RefundOwed and a new refund can be started.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, attempt.TenantId.Value, now - attempt.CreatedAt);
            return true;
        }

        // The xmin token did not match: another path (a callback that settled it, the host) moved the row between our read and our write. Left as that writer settled it.
        _logger.LogInformation(
            "T2P refund attempt {AttemptId} (tenant {TenantId}) was settled by another writer while the sweep was closing it as never opened; left as it is.",
            attempt.Id, attempt.TenantId.Value);
        return false;
    }
}
