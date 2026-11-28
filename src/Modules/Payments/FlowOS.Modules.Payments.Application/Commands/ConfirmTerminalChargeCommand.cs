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

// #6408 — settle-by-status (INV-PAY-023): a monobank Tap-to-Phone payment settles or fails ONLY on monobank's own
// answer to GET …/t2p/terminal/payment/external/status, asked with the merchant token of the order's PAYEE (D52-X49)
// for THIS payment's id. Whoever asks — the anonymous callback endpoint, the operator returning to FlowOS, a retry, the reconciliation
// sweep (#6409) — asks through here, and nothing they bring is evidence. monobank signs its callback with a key it
// hands out only through support (#6410), so a callback body is exactly as trustworthy as any anonymous POST; this
// way a forged "success" makes FlowOS ask the bank and hear the truth.
//
// Tenant-scoped end to end: the payment is read with the tenant the caller names, so a mismatched (tenant, payment)
// pair finds nothing, and the status read is authenticated with the payee's token, so monobank itself answers 404
// for another merchant's payment.
public sealed record ConfirmTerminalChargeCommand(TenantId TenantId, PaymentId PaymentId);

public enum TerminalChargeOutcome
{
    /// <summary>Not a monobank terminal payment of this tenant — nothing asked, nothing changed.</summary>
    NotApplicable = 1,
    /// <summary>The row was already settled or failed before this call; the bank was not asked again.</summary>
    AlreadyResolved = 2,
    /// <summary>monobank confirmed the charge; the payment is Completed (or RefundOwed on an amount mismatch).</summary>
    Completed = 3,
    /// <summary>monobank reported a decline or an unfinished operation; the payment is Failed.</summary>
    Failed = 4,
    /// <summary>monobank answered that the operation is still in progress.</summary>
    Pending = 5,
    /// <summary>monobank has no payment with this id — the link was never used (or not yet).</summary>
    NotFound = 6,
    /// <summary>No usable answer (transport, credential, rate limit, a success without a reference): ask again.</summary>
    Inconclusive = 7,
}

public sealed class ConfirmTerminalChargeHandler
{
    private const string SuccessStatus = "success";
    private const string PendingStatus = "pending";
    private const string NotCompletedSuffix = "_not_completed";
    private const int MaxFailureCodeLength = 128;

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalApiClient _monobank;
    private readonly MarkPosChargeCompletedHandler _complete;
    private readonly MarkPosChargeFailedHandler _fail;
    private readonly ILogger<ConfirmTerminalChargeHandler> _logger;

    public ConfirmTerminalChargeHandler(
        IPaymentRepository payments, IOrderRepository orders, IPaymentProviderCredentialResolver credentials, IMonobankTerminalApiClient monobank,
        MarkPosChargeCompletedHandler complete, MarkPosChargeFailedHandler fail,
        ILogger<ConfirmTerminalChargeHandler>? logger = null)
    {
        _payments = payments;
        _orders = orders;
        _credentials = credentials;
        _monobank = monobank;
        _complete = complete;
        _fail = fail;
        _logger = logger ?? NullLogger<ConfirmTerminalChargeHandler>.Instance;
    }

    public async Task<TerminalChargeOutcome> HandleAsync(ConfirmTerminalChargeCommand command, CancellationToken cancellationToken)
    {
        var payment = await _payments.FindAsync(command.PaymentId, command.TenantId, cancellationToken).ConfigureAwait(false);
        // A Tap-to-Phone refund attempt carries the same provider and a handle too (#6425), but it is not a charge:
        // settling it here would record money received on a row that sends money out (#8692).
        if (payment is not { Provider: PaymentProvider.MonobankTerminal, Kind: not SettlementKind.Refund, PosOperationToken: { } handle })
            return TerminalChargeOutcome.NotApplicable;

        // Expired stays askable: an expiry is a presumption, and a late success must still land (INV-PAY-016). So does Failed
        // (#10905 H5): a refusal is the bank's word at one moment, and a success read afterwards is money that moved — it lands as
        // RefundOwed after the refusal's grace lapsed and completes inside it (#11263), the way a Monobank success after a failure does.
        if (payment.Status is not (PaymentStatus.Pending or PaymentStatus.Expired or PaymentStatus.Failed))
            return TerminalChargeOutcome.AlreadyResolved;

        var payee = await _orders.PayeeOfAsync(command.TenantId, payment.OrderId, cancellationToken).ConfigureAwait(false);

        string merchantToken;
        try
        {
            var resolved = await _credentials
                .ResolveAsync(payee, PaymentProvider.MonobankTerminal, cancellationToken)
                .ConfigureAwait(false);
            merchantToken = MonobankTerminalCredential.Decode(resolved.PlaintextCredential).MerchantToken;
        }
        // A disconnected or malformed credential is not the bank's answer: the row stays as it is. Rotation and
        // disconnect are refused while this row is Pending (INV-PAY-012), so reaching here is rare.
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning("T2P status read for payment {PaymentId} skipped: {Reason}.", payment.Id, ex.Message);
            return TerminalChargeOutcome.Inconclusive;
        }

        var answer = await _monobank.GetPaymentStatusAsync(handle.Value, merchantToken, cancellationToken).ConfigureAwait(false);
        if (answer is null)
        {
            // #10905 — the bank's answer did not reach us (throttle, transport, non-2xx, bad JSON); the row stays as it is and nothing says why.
            _logger.LogWarning(
                "T2P status read for payment {PaymentId} (order {OrderId}, tenant {TenantId}) was inconclusive: no usable answer from the bank; payment stays {PaymentStatus}.",
                payment.Id, payment.OrderId, command.TenantId.Value, payment.Status);
            return TerminalChargeOutcome.Inconclusive;
        }

        if (answer.Kind is MonobankTerminalStatusKind.NotFound)
        {
            _logger.LogWarning(
                "T2P status read for payment {PaymentId} (order {OrderId}, tenant {TenantId}): the bank does not know operation {Operation}; payment stays {PaymentStatus}.",
                payment.Id, payment.OrderId, command.TenantId.Value, handle.Value, payment.Status);
            return TerminalChargeOutcome.NotFound;
        }

        var status = answer.Status ?? string.Empty;
        _logger.LogInformation(
            "T2P status read for payment {PaymentId} (order {OrderId}, tenant {TenantId}): bank status {Status}, response code {ResponseCode}, message {ErrorMessage}; payment is {PaymentStatus}.",
            payment.Id, payment.OrderId, command.TenantId.Value, status, answer.ResponseCode, answer.ErrorMessage, payment.Status);

        if (status.Equals(SuccessStatus, StringComparison.OrdinalIgnoreCase))
            return await SettleAsync(command, answer, cancellationToken).ConfigureAwait(false);

        if (status.Equals(PendingStatus, StringComparison.OrdinalIgnoreCase))
            return TerminalChargeOutcome.Pending;

        if (IsFailure(status) && payment.Status is PaymentStatus.Failed)
            return TerminalChargeOutcome.AlreadyResolved;

        if (IsFailure(status))
        {
            await _fail.HandleAsync(new MarkPosChargeFailedCommand(command.TenantId, command.PaymentId, FailureCode(answer)), cancellationToken)
                .ConfigureAwait(false);
            _logger.LogWarning(
                "T2P charge {PaymentId} (order {OrderId}, tenant {TenantId}) marked Failed from {PreviousStatus}: bank status {Status}, code {FailureCode}.",
                payment.Id, payment.OrderId, command.TenantId.Value, payment.Status, status, FailureCode(answer));
            return TerminalChargeOutcome.Failed;
        }

        // A status word the docs do not name decides nothing — a guessed failure is the one answer that cannot be
        // walked back (#5053).
        _logger.LogWarning("T2P status read for payment {PaymentId} returned an unknown status {Status}; left unchanged.", payment.Id, status);
        return TerminalChargeOutcome.Inconclusive;
    }

    private async Task<TerminalChargeOutcome> SettleAsync(
        ConfirmTerminalChargeCommand command, MonobankTerminalStatusAnswer answer, CancellationToken cancellationToken)
    {
        // rrn/approvalCode arrive only once the statement is built; the bank's own transaction id (or monobank's
        // internal payment id) is available immediately and is what the ledger records.
        var bankReference = answer.TransactionId ?? answer.InternalPaymentId;
        if (bankReference is null)
        {
            _logger.LogWarning("T2P status read for payment {PaymentId} said success but carried no reference; asking again later.", command.PaymentId);
            return TerminalChargeOutcome.Inconclusive;
        }

        // An amount in another currency is not comparable to kopecks of hryvnia, so it is reported as unknown
        // rather than as a number that happens to match; monobank documents UAH as the only value.
        var reported = answer.Currency is null or "UAH" or "980" ? answer.AmountKopecks : null;
        if (answer.Currency is not (null or "UAH" or "980"))
            _logger.LogError("T2P payment {PaymentId} settled in unexpected currency {Currency}.", command.PaymentId, answer.Currency);

        await _complete.HandleAsync(
            new MarkPosChargeCompletedCommand(command.TenantId, command.PaymentId, bankReference, reported), cancellationToken)
            .ConfigureAwait(false);
        return TerminalChargeOutcome.Completed;
    }

    private static bool IsFailure(string status) =>
        status.Equals("rejected", StringComparison.OrdinalIgnoreCase)
        || status.Equals("failed", StringComparison.OrdinalIgnoreCase)
        || status.EndsWith(NotCompletedSuffix, StringComparison.OrdinalIgnoreCase);

    // monobank: the fail callback carries only a code ("801-55:Невірний пін-код" → "801-55"); the free text never
    // reaches the ledger. Falls back to the status word so the row always says something.
    private static string FailureCode(MonobankTerminalStatusAnswer answer)
    {
        var fromMessage = answer.ErrorMessage?.Split(':', 2)[0].Trim();
        var code = answer.ResponseCode
            ?? (string.IsNullOrEmpty(fromMessage) ? null : fromMessage)
            ?? $"monobank.{answer.Status}";
        return code.Length > MaxFailureCodeLength ? code[..MaxFailureCodeLength] : code;
    }
}
