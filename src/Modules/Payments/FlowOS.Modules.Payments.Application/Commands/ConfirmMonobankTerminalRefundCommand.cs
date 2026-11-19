// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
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
    /// refund WAS made: money left with no record that settles it. Nothing is changed here; an Error is logged for a person to reconcile.</summary>
    PaidAfterClosed = 8,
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
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalApiClient _monobank;
    private readonly ILogger<ConfirmMonobankTerminalRefundHandler> _logger;

    public ConfirmMonobankTerminalRefundHandler(
        IPaymentRepository payments, IPaymentProviderCredentialResolver credentials, IMonobankTerminalApiClient monobank,
        ILogger<ConfirmMonobankTerminalRefundHandler>? logger = null)
    {
        _payments = payments;
        _credentials = credentials;
        _monobank = monobank;
        _logger = logger ?? NullLogger<ConfirmMonobankTerminalRefundHandler>.Instance;
    }

    public async Task<TerminalRefundOutcome> HandleAsync(ConfirmMonobankTerminalRefundCommand command, CancellationToken cancellationToken)
    {
        var attempt = await _payments.FindAsync(command.RefundAttemptId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (attempt is not { Kind: SettlementKind.Refund, Provider: PaymentProvider.MonobankTerminal, PosOperationToken: { } handle })
            return TerminalRefundOutcome.NotApplicable;

        var closedAsNeverOpened = attempt is { Status: PaymentStatus.RefundFailed, FailureCode: NeverOpenedCode };
        if (!attempt.IsSettleable && !closedAsNeverOpened)
            return TerminalRefundOutcome.AlreadyResolved;

        string merchantToken;
        try
        {
            var resolved = await _credentials
                .ResolveAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.MonobankTerminal, cancellationToken)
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
            return ReadAfterClosure(attempt, answer, command);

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
            return await SettleAsync(command, attempt, cancellationToken).ConfigureAwait(false);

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
        ConfirmMonobankTerminalRefundCommand command, Payment attempt, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var original = await _payments.FindAsync(attempt.RefundOfPaymentId!.Value, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);

        var settlements = await _payments.GetByOrderAsync(attempt.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);
        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements.Where(p => p.Id != attempt.Id));

        attempt.MarkRefundConfirmed(now);

        // DEC-069-A ruling #1, same as SettleRefundHandler.ApplyRefundOutcome: no PartiallyRefunded status —
        // the original row stays RefundOwed until the ledger, recomputed with THIS attempt included, shows
        // nothing left. attempt.Description carries the reason it was created with (CreateRefundAttempt
        // stores it there, same as every other settlement row).
        if (alreadyRefunded + attempt.AmountKopecks >= original.AmountKopecks && original.Status is not PaymentStatus.Refunded)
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

            if (reloadedAttempt.IsSettleable)
            {
                reloadedAttempt.MarkRefundConfirmed(now);
                if (alreadyRefunded + reloadedAttempt.AmountKopecks >= reloadedOriginal.AmountKopecks && reloadedOriginal.Status is not PaymentStatus.Refunded)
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

    // #10905 — an attempt closed as never opened is only a presumption, and the closed row can no longer be settled by this path. If the bank now says the
    // refund was made (a very late first sync from the operator's phone), the money has left and the ledger still shows the charge RefundOwed: a host
    // pressing «Повернути» again would pay it twice. Said at Error, which pages the incidents topic, with everything needed to reconcile by hand.
    private TerminalRefundOutcome ReadAfterClosure(Payment attempt, MonobankTerminalStatusAnswer answer, ConfirmMonobankTerminalRefundCommand command)
    {
        if (answer.Kind is MonobankTerminalStatusKind.Found
            && string.Equals(answer.Status, SuccessStatus, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(
                "T2P refund attempt {AttemptId} (original {OriginalId}, order {OrderId}, tenant {TenantId}) was closed as never opened at {ClosedAt}, but the bank now reports it succeeded "
                + "(transaction {Transaction}, amount {Amount} kopecks): the money left and no row records it. Do not refund the charge again; settle the ledger by hand.",
                attempt.Id, attempt.RefundOfPaymentId?.Value, attempt.OrderId, command.TenantId.Value, attempt.FailedAt, answer.TransactionId ?? answer.InternalPaymentId, answer.AmountKopecks);
            return TerminalRefundOutcome.PaidAfterClosed;
        }

        return TerminalRefundOutcome.AlreadyResolved;
    }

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
