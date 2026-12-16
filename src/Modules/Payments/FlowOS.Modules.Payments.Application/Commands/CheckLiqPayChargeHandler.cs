// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.Json;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #12366 — a LiqPay callback can be lost, so the sweeps that give up on a charge (expiry, failure lapse) ask LiqPay first. A confirmed success goes
// through the very path a callback takes. `payment_not_found` is the ordinary answer for a checkout nobody paid.
public sealed class CheckLiqPayChargeHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly ILiqPayStatusClient _status;
    private readonly ProcessLiqPayCallbackHandler _callback;
    private readonly LiqPayCallbackPolicy _policy;
    private readonly ILogger<CheckLiqPayChargeHandler> _logger;

    public CheckLiqPayChargeHandler(
        IPaymentRepository payments, IOrderRepository orders, ILiqPayStatusClient status, ProcessLiqPayCallbackHandler callback, LiqPayCallbackPolicy policy,
        ILogger<CheckLiqPayChargeHandler> logger)
    {
        _payments = payments;
        _orders = orders;
        _status = status;
        _callback = callback;
        _policy = policy;
        _logger = logger;
    }

    private enum Answer
    {
        NothingPaid,
        Paid,
        PaidUnrecorded,
        Unknown,
    }

    // One outbound call per row with a 10 s deadline: two sweeps share a 15-minute tick, so each asks about at most this many.
    public const int AsksPerRun = 25;

    public static bool Applies(Payment payment) => payment is { Provider: PaymentProvider.LiqPay, Kind: SettlementKind.Charge };

    /// <summary>Whether the sweep may now close this charge as unpaid.</summary>
    /// <param name="giveUp">The row has waited past the sweep's bound: an unanswered question no longer holds it.</param>
    public async Task<bool> MayCloseAsync(Payment payment, bool giveUp, DateTimeOffset now, CancellationToken cancellationToken)
    {
        Answer answer;
        try
        {
            answer = await AskAsync(payment, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One row that cannot be asked about must not stop the sweep for the rows behind it.
            _logger.LogError(ex, "LiqPay status check failed for payment {PaymentId} (tenant {TenantId}).", payment.Id, payment.TenantId.Value);
            answer = Answer.Unknown;
        }

        // A confirmed charge is never given up on: the next tick asks and records again.
        if (answer is not Answer.Unknown)
            return answer is Answer.NothingPaid;

        if (giveUp)
            _logger.LogError(
                "Payment {PaymentId} (order {OrderId}, tenant {TenantId}, ref {ProviderOrderRef}): LiqPay never said whether it was paid; closed as unpaid. Check the merchant cabinet.",
                payment.Id, payment.OrderId, payment.TenantId.Value, payment.ProviderOrderRef);

        return giveUp;
    }

    private async Task<Answer> AskAsync(Payment payment, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(payment.OrderId, payment.TenantId, cancellationToken).ConfigureAwait(false);
        var payee = order?.Payee ?? ConnectionOwner.Studio(payment.TenantId);

        string? body;
        try
        {
            body = await _status.GetChargeStatusAsync(payee, payment.ProviderOrderRef, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message.StartsWith("payment.", StringComparison.Ordinal))
        {
            // Only the resolver's own refusals: EF reports a database failure with the same type, and that row has not been asked about.
            // A disconnected payee is an ordinary state; there is nobody to ask, so the sweep proceeds as it did before.
            _logger.LogWarning(
                ex, "LiqPay status of payment {PaymentId} (tenant {TenantId}) cannot be asked: the credential of payee {Payee} does not resolve.",
                payment.Id, payment.TenantId.Value, payee);
            return Answer.NothingPaid;
        }

        if (body is null || !TryReadStatus(body, out var word, out var errorCode))
            return Answer.Unknown;

        await RecordModeAsync(payment, payee, word, now, cancellationToken).ConfigureAwait(false);

        if (word is "success" || (word is "sandbox" && _policy.AllowSandboxSuccess))
            return await SettleAsync(payment, body, now, cancellationToken).ConfigureAwait(false);

        if (word is "failure" or "error" or "reversed" or "sandbox")
        {
            // `error` is also how LiqPay refuses the question itself (a wrong key), so anything but «no such payment» is worth a line.
            if (word is "error" && errorCode is not "payment_not_found")
                _logger.LogWarning(
                    "LiqPay answered error {ErrCode} for payment {PaymentId} (tenant {TenantId}); treated as unpaid.",
                    errorCode, payment.Id, payment.TenantId.Value);
            return Answer.NothingPaid;
        }

        // processing, wait_*, 3ds_verify and the like: the money may still land.
        _logger.LogInformation(
            "LiqPay reports {Status} for payment {PaymentId} (tenant {TenantId}); not closed this tick.", word, payment.Id, payment.TenantId.Value);
        return Answer.Unknown;
    }

    // #10997 — a note about the account, never worth the answer about the money: a paid charge is still recorded.
    private async Task RecordModeAsync(Payment payment, ConnectionOwner payee, string word, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await _callback.RecordModeAsync(payee, word, now, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "LiqPay mode of payee {Payee} could not be stored (payment {PaymentId}, tenant {TenantId}).", payee, payment.Id, payment.TenantId.Value);
            _payments.DiscardUnsaved();
        }
    }

    private async Task<Answer> SettleAsync(Payment payment, string body, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var data = Convert.ToBase64String(Encoding.UTF8.GetBytes(body));
        if (!LiqPayCallbackPayload.TryParse(data, out var payload) || payload.OrderId != payment.ProviderOrderRef)
        {
            _logger.LogError(
                "LiqPay status answer for payment {PaymentId} (tenant {TenantId}) does not name its reference {ProviderOrderRef}; not applied.",
                payment.Id, payment.TenantId.Value, payment.ProviderOrderRef);
            return Answer.Unknown;
        }

        _logger.LogWarning(
            "LiqPay reports {Status} for payment {PaymentId} (tenant {TenantId}, {PaymentStatus}) whose callback never applied.",
            payload.Status, payment.Id, payment.TenantId.Value, payment.Status);

        try
        {
            var (_, applied) = await _callback.SettleAsync(
                payment,
                new ProcessLiqPayCallbackCommand(
                    payment.TenantId, data, Signature: string.Empty, payload.OrderId, payload.Status, payload.FailureCode,
                    payload.CardToken, payload.CardMask, payload.CardBrand, payload.AmountKopecks),
                now, cancellationToken).ConfigureAwait(false);

            return applied ? Answer.Paid : Answer.PaidUnrecorded;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Payment {PaymentId} (tenant {TenantId}) is paid at LiqPay and could not be recorded.", payment.Id, payment.TenantId.Value);
            _payments.DiscardUnsaved();
            return Answer.PaidUnrecorded;
        }
    }

    private static bool TryReadStatus(string body, out string status, out string? errorCode)
    {
        status = string.Empty;
        errorCode = null;
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("status", out var word) || word.ValueKind != JsonValueKind.String)
                return false;

            status = word.GetString() ?? string.Empty;
            errorCode = root.TryGetProperty("err_code", out var code) && code.ValueKind == JsonValueKind.String ? code.GetString() : null;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
