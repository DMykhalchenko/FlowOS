// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6425 — settle-by-status (INV-PAY-023/024): a monobank Tap-to-Phone REFUND settles or fails only on
// monobank's own answer to the same status read the charge uses, asked about the refund attempt's OWN
// external id (never the original charge's — the two are separate T2P operations at the bank). Whoever
// asks — the anonymous callback endpoint, the operator returning to FlowOS, a retry, the reconciliation
// sweep — asks through here, exactly as ConfirmTerminalChargeCommand is the charge's one path.
public sealed record ConfirmMonobankTerminalRefundCommand(TenantId TenantId, PaymentId RefundAttemptId);

public enum TerminalRefundOutcome
{
    /// <summary>Not a monobank terminal refund attempt of this tenant — nothing asked, nothing changed.</summary>
    NotApplicable = 1,
    /// <summary>The row was already settled or failed before this call; the bank was not asked again.</summary>
    AlreadyResolved = 2,
    /// <summary>monobank confirmed the refund; the attempt is Completed (and the original row Refunded once
    /// the ledger, recomputed with this attempt included, shows nothing left — DEC-069-A ruling #1).</summary>
    Completed = 3,
    /// <summary>monobank reported a decline or an unfinished operation; the attempt is RefundFailed. The
    /// original charge is untouched and stays RefundOwed so the host can retry.</summary>
    Failed = 4,
    /// <summary>monobank answered that the operation is still in progress.</summary>
    Pending = 5,
    /// <summary>monobank has no payment with this id — the refund link was never used (or not yet).</summary>
    NotFound = 6,
    /// <summary>No usable answer (transport, credential, rate limit, a success without a reference): ask again.</summary>
    Inconclusive = 7,
    /// <summary>The attempt had been closed as never opened (<see cref="ConfirmMonobankTerminalRefundHandler.NeverOpenedCode"/>) and monobank now says the
    /// refund WAS made for the amount the attempt asked: the attempt is settled (Completed), and the original row Refunded once the ledger shows nothing left.</summary>
    PaidAfterClosed = 8,
    /// <summary>The same, but the bank's amount is not the attempt's: the money that left is not the money the ledger would record, so nothing is changed here and an
    /// Error is logged for a person to reconcile (#10937).</summary>
    PaidAfterClosedAmountDiffers = 9,
    /// <summary>monobank reports success on an open attempt, but its amount is not the attempt's (or it names none, or another currency): nothing is settled,
    /// the attempt stays open and an Error is logged for a person (#12390).</summary>
    AmountDiffers = 10,
}

public sealed class ConfirmMonobankTerminalRefundHandler
{
    private const string SuccessStatus = "success";
    private const string PendingStatus = "pending";
    private const string NotCompletedSuffix = "_not_completed";
    private const int MaxFailureCodeLength = 128;

    // #10905 — the failure code of an attempt closed because monobank never saw its link (see ReconcileTerminalRefundsHandler). It is a presumption, not the
    // bank's refusal, so an attempt carrying it is still asked about when a callback or the operator's return reaches this handler.
    public const string NeverOpenedCode = "terminal.link_never_used";

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalApiClient _monobank;
    private readonly ILogger<ConfirmMonobankTerminalRefundHandler> _logger;
    private readonly TimeProvider _clock;

    public ConfirmMonobankTerminalRefundHandler(
        IPaymentRepository payments, IOrderRepository orders, IPaymentProviderCredentialResolver credentials, IMonobankTerminalApiClient monobank,
        ILogger<ConfirmMonobankTerminalRefundHandler>? logger = null, TimeProvider? clock = null)
    {
        _payments = payments;
        _orders = orders;
        _credentials = credentials;
        _monobank = monobank;
        _logger = logger ?? NullLogger<ConfirmMonobankTerminalRefundHandler>.Instance;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<TerminalRefundOutcome> HandleAsync(ConfirmMonobankTerminalRefundCommand command, CancellationToken cancellationToken)
    {
        var attempt = await _payments.FindAsync(command.RefundAttemptId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (attempt is not { Kind: SettlementKind.Refund, Provider: PaymentProvider.MonobankTerminal, PosOperationToken: { } handle })
            return TerminalRefundOutcome.NotApplicable;

        var closedAsNeverOpened = attempt is { Status: PaymentStatus.RefundFailed, FailureCode: NeverOpenedCode };
        if (!attempt.IsSettleable && !closedAsNeverOpened)
            return TerminalRefundOutcome.AlreadyResolved;

        var payee = await _orders.PayeeOfAsync(command.TenantId, attempt.OrderId, cancellationToken).ConfigureAwait(false);

        string merchantToken;
        try
        {
            var resolved = await _credentials
                .ResolveAsync(payee, PaymentProvider.MonobankTerminal, cancellationToken)
                .ConfigureAwait(false);
            merchantToken = MonobankTerminalCredential.Decode(resolved.PlaintextCredential).MerchantToken;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("T2P refund status read for attempt {PaymentId} skipped: {Reason}.", attempt.Id, ex.Message);
            return TerminalRefundOutcome.Inconclusive;
        }

        var answer = await _monobank.GetPaymentStatusAsync(handle.Value, merchantToken, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            _logger.LogWarning(
                "T2P refund status read for attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was inconclusive: no usable answer from the bank; attempt stays {AttemptStatus}.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, attempt.Status);
            return TerminalRefundOutcome.Inconclusive;
        }

        if (closedAsNeverOpened)
            return await ReadAfterClosureAsync(attempt, answer, command, cancellationToken).ConfigureAwait(false);

        if (answer.Kind is MonobankTerminalStatusKind.NotFound)
        {
            _logger.LogWarning(
                "T2P refund status read for attempt {AttemptId} (original {OriginalId}, tenant {TenantId}): the bank does not know operation {Operation}; attempt stays {AttemptStatus}.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, command.TenantId.Value, handle.Value, attempt.Status);
            return TerminalRefundOutcome.NotFound;
        }

        var status = answer.Status ?? string.Empty;
        _logger.LogInformation(
            "T2P refund status read for attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}): bank status {Status}, response code {ResponseCode}, message {ErrorMessage}; attempt is {AttemptStatus}.",
            attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, status, answer.ResponseCode, answer.ErrorMessage, attempt.Status);

        if (status.Equals(SuccessStatus, StringComparison.OrdinalIgnoreCase))
        {
            var bankKopecks = ConfirmedKopecks(answer);
            if (bankKopecks == attempt.AmountKopecks)
                return await SettleAsync(command, attempt, afterClosure: false, cancellationToken).ConfigureAwait(false);

            // #12415 (D52-X73 п. 2) — asked again every tick once flagged: an answer already known is not a new error.
            var alreadyKnown = bankKopecks is not > 0 && attempt.RefundSuccessWithoutAmount && attempt.RefundUnconfirmedAt is not null;

            // #12415 (D52-X72) — the host is shown the bank's figure and «Повернення пройшло» records it. A lost race means another writer moved the row: it is theirs.
            if (bankKopecks is > 0)
            {
                attempt.RecordReportedRefundAmount(bankKopecks.Value, _clock.GetUtcNow());
                if (!await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
                    return TerminalRefundOutcome.AlreadyResolved;
            }
            else if (!attempt.RefundSuccessWithoutAmount)
            {
                attempt.RecordRefundSuccessWithoutAmount();
                if (!await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
                    return TerminalRefundOutcome.AlreadyResolved;
            }

            if (alreadyKnown)
                return TerminalRefundOutcome.AmountDiffers;

            // #12390 — as after a closure (#10937): for a money transition «unknown» is not «equal». The open attempt keeps the charge's refund slot, so nobody can pay it again.
            _logger.LogError(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}): the bank reports a refund (transaction {Transaction}) of {BankAmount} {Currency} kopecks "
                + "where the attempt asked {AttemptAmount}: nothing is settled and the attempt stays open. Do not refund the charge again; settle the ledger by hand.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, answer.TransactionId ?? answer.InternalPaymentId, answer.AmountKopecks, answer.Currency, attempt.AmountKopecks);
            return TerminalRefundOutcome.AmountDiffers;
        }

        if (status.Equals(PendingStatus, StringComparison.OrdinalIgnoreCase))
            return TerminalRefundOutcome.Pending;

        if (IsFailure(status))
        {
            attempt.MarkRefundRejected(FailureCode(answer), DateTimeOffset.UtcNow);
            if (!await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
            _logger.LogWarning(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) rejected by the bank: status {Status}, code {FailureCode}; the original stays as it was.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, status, attempt.FailureCode);
            return TerminalRefundOutcome.Failed;
        }

        _logger.LogWarning("T2P refund status read for attempt {PaymentId} returned an unknown status {Status}; left unchanged.", attempt.Id, status);
        return TerminalRefundOutcome.Inconclusive;
    }

    private async Task<TerminalRefundOutcome> SettleAsync(
        ConfirmMonobankTerminalRefundCommand command, Payment attempt, bool afterClosure, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var original = await _payments.FindAsync(attempt.RefundOfPaymentId!.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);

        var settlements = await _payments.GetByOrderAsync(attempt.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements.Where(p => p.Id != attempt.Id));

        Confirm(attempt, afterClosure, now);

        // #10937 — a refund the bank made after the attempt was closed can land on a charge that a LATER attempt has already refunded: the money has left twice. The ledger
        // records what happened rather than refusing it, and a person is told, because no code can take the second payment back.
        if (afterClosure && alreadyRefunded + attempt.AmountKopecks > original.ReceivedKopecks)
            _logger.LogError(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was confirmed by the bank after it had been closed as never opened, "
                + "but the charge is already refunded {AlreadyRefunded} of {Charge} kopecks by other attempts: it was refunded more than once. Reconcile with the bank by hand.",
                attempt.Id, original.Id, attempt.OrderId, command.TenantId.Value, alreadyRefunded, original.ReceivedKopecks);

        // DEC-069-A ruling #1, same as SettleRefundHandler.ApplyRefundOutcome: no PartiallyRefunded status —
        // the original row stays RefundOwed until the ledger, recomputed with THIS attempt included, shows
        // nothing left. attempt.Description carries the reason it was created with (CreateRefundAttempt
        // stores it there, same as every other settlement row).
        if (alreadyRefunded + attempt.AmountKopecks >= original.RefundDueKopecks && original.Status is not PaymentStatus.Refunded)
            original.MarkRefunded(attempt.Description, now);

        // #5064 — same lost-race shape as SettleRefundHandler/MarkPosChargeCompletedHandler: a concurrent
        // authoritative writer between the read above and this write reloads and reapplies once, safe because
        // MarkRefundConfirmed/MarkRefunded both no-op (via IsSettleable / already-Refunded) on a re-application.
        if (!await _payments.TrySaveConcurrentlyAsync([attempt, original], cancellationToken).ConfigureAwait(false))
        {
            var reloadedAttempt = await _payments.FindAsync(attempt.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);
            var reloadedOriginal = await _payments.FindAsync(original.Id, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);

            if (afterClosure ? reloadedAttempt.Status is PaymentStatus.RefundFailed : reloadedAttempt.IsSettleable)
            {
                Confirm(reloadedAttempt, afterClosure, now);
                if (alreadyRefunded + reloadedAttempt.AmountKopecks >= reloadedOriginal.RefundDueKopecks && reloadedOriginal.Status is not PaymentStatus.Refunded)
                    reloadedOriginal.MarkRefunded(reloadedAttempt.Description, now);
            }

            if (!await _payments.TrySaveConcurrentlyAsync([reloadedAttempt, reloadedOriginal], cancellationToken).ConfigureAwait(false))
                throw new InvalidOperationException(DomainErrorCodes.Payment.ConcurrentModification);
        }

        _logger.LogInformation(
            "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) confirmed: {Amount} kopecks of {Charge}; original now {OriginalStatus}.",
            attempt.Id, original.Id, attempt.OrderId, command.TenantId.Value, attempt.AmountKopecks, original.AmountKopecks, original.Status);
        return TerminalRefundOutcome.Completed;
    }

    private static void Confirm(Payment attempt, bool afterClosure, DateTimeOffset now)
    {
        if (afterClosure)
            attempt.MarkRefundConfirmedAfterClosure(now);
        else
            attempt.MarkRefundConfirmed(now);
    }

    // #10905 — an attempt closed as never opened is only a presumption. If the bank now says the refund was made (a very late first sync from the operator's phone),
    // the money has left and the ledger still shows the charge RefundOwed: a host pressing «Повернути» again would pay it twice.
    //
    // #10937 — so the attempt is settled, through the same path the bank's confirmation of an open attempt takes. Only when the bank's amount is the attempt's own: a refund for
    // another amount, or one that names none, is not the refund the ledger would record, and is left at Error (which pages the incidents topic) for a person, as before.
    private async Task<TerminalRefundOutcome> ReadAfterClosureAsync(
        Payment attempt, MonobankTerminalStatusAnswer answer, ConfirmMonobankTerminalRefundCommand command, CancellationToken cancellationToken)
    {
        if (answer.Kind is not MonobankTerminalStatusKind.Found
            || !string.Equals(answer.Status, SuccessStatus, StringComparison.OrdinalIgnoreCase))
            return TerminalRefundOutcome.AlreadyResolved;

        // An answer with no amount cannot be compared, so it is not settled either (review of #11135): for a money transition «unknown» is not «equal».
        var bankKopecks = ConfirmedKopecks(answer);
        if (bankKopecks != attempt.AmountKopecks)
        {
            // #12438 (D52-X73 п. 1) — more left than was asked: the space gets its line in «Події» too. A lost race loses the line, never the error below: nothing may ask again.
            if (bankKopecks > attempt.AmountKopecks)
            {
                attempt.RecordRefundOverReturnedAfterClosure(bankKopecks.Value, _clock.GetUtcNow());
                await _payments.TrySaveConcurrentlyAsync(attempt, cancellationToken).ConfigureAwait(false);
            }

            _logger.LogError(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was closed as never opened at {ClosedAt}, but the bank now reports a refund "
                + "(transaction {Transaction}) of {BankAmount} kopecks where the attempt asked {AttemptAmount}: the money left and no row records it. Do not refund the charge again; settle the ledger by hand.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, attempt.FailedAt, answer.TransactionId ?? answer.InternalPaymentId, answer.AmountKopecks, attempt.AmountKopecks);
            return TerminalRefundOutcome.PaidAfterClosedAmountDiffers;
        }

        _logger.LogWarning(
            "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was closed as never opened at {ClosedAt}, but the bank now reports it succeeded "
            + "(transaction {Transaction}, amount {Amount} kopecks): settling the attempt.",
            attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, attempt.FailedAt, answer.TransactionId ?? answer.InternalPaymentId, answer.AmountKopecks);

        await SettleAsync(command, attempt, afterClosure: true, cancellationToken).ConfigureAwait(false);
        return TerminalRefundOutcome.PaidAfterClosed;
    }

    // An amount in another currency is not comparable to kopecks of hryvnia, so it is unknown rather than a number that happens to match (as the charge reads it).
    private static long? ConfirmedKopecks(MonobankTerminalStatusAnswer answer) => answer.Currency is null or "UAH" or "980" ? answer.AmountKopecks : null;

    private static bool IsFailure(string status) =>
        status.Equals("rejected", StringComparison.OrdinalIgnoreCase)
        || status.Equals("failed", StringComparison.OrdinalIgnoreCase)
        || status.EndsWith(NotCompletedSuffix, StringComparison.OrdinalIgnoreCase);

    private static string FailureCode(MonobankTerminalStatusAnswer answer)
    {
        var fromMessage = answer.ErrorMessage?.Split(':', 2)[0].Trim();
        var code = answer.ResponseCode
            ?? (string.IsNullOrEmpty(fromMessage) ? null : fromMessage)
            ?? $"monobank.{answer.Status}";
        return code.Length > MaxFailureCodeLength ? code[..MaxFailureCodeLength] : code;
    }
}
