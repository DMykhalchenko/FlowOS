// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6425 — the T2P sibling of SettleRefundCommand: a monobank Tap-to-Phone refund is a desk handoff, not a
// server-to-server provider call, so it does not go through IRefundProviderRegistry (which the charge
// already proved doesn't fit this rail either — #6407 gave the charge its own Start/Confirm pair instead
// of an IChargeProvider). The host-facing "Повернути" entry point dispatches here on Payment.Provider ==
// MonobankTerminal, the same seam SettleRefundHandler's `_refundProviders.For(original.Provider)` is for
// every other rail.
//
// D52-X49 (#11727) — only the order's payee starts it (INV-PAY-040), on the terminal they connected themselves.
//
// The refund attempt's own operation handle settles later, via ConfirmMonobankTerminalRefundCommand — the
// bank's authenticated status read is the only evidence (INV-PAY-023/INV-PAY-024), never this call's own
// return.
public sealed record StartMonobankTerminalRefundCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentId OriginalPaymentId,
    // Null = the original row's full remaining refundable amount (mirrors SettleRefundCommand).
    long? AmountKopecks,
    string Reason,
    string CallbackUrlBase,
    string? ReturnUrlBase = null);

public sealed record MonobankTerminalRefundStarted(PaymentId RefundAttemptId, string DeeplinkUrl);

public sealed class StartMonobankTerminalRefundHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalApiClient _monobank;
    private readonly IMonobankTerminalDeeplinkBuilder _deeplinks;
    private readonly TimeProvider _clock;
    private readonly ILogger<StartMonobankTerminalRefundHandler>? _logger;

    public StartMonobankTerminalRefundHandler(
        IPaymentRepository payments, IOrderRepository orders, IPaymentProviderConnectionRepository connections,
        IPaymentProviderCredentialResolver credentials, IMonobankTerminalApiClient monobank,
        IMonobankTerminalDeeplinkBuilder deeplinks, TimeProvider? clock = null,
        ILogger<StartMonobankTerminalRefundHandler>? logger = null)
    {
        _logger = logger;
        _payments = payments;
        _orders = orders;
        _connections = connections;
        _credentials = credentials;
        _monobank = monobank;
        _deeplinks = deeplinks;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<MonobankTerminalRefundStarted> HandleAsync(
        StartMonobankTerminalRefundCommand command, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.CallbackUrlBase);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Reason);

        // Everything that can refuse is asked BEFORE the attempt is written — same reasoning as
        // StartMonobankTerminalChargeHandler: a Pending row whose link could never be built would block
        // the next attempt (a live attempt refuses via uq_payments_pending_refund) for a refund that never
        // began.
        if (!_deeplinks.IsConfigured)
            throw Refused(command, DomainErrorCodes.Payment.TerminalIntegratorNotConfigured);

        // #12069 — the order's lock, before the first tracked read, as SettleRefundHandler takes it: a terminal charge settled late is RefundOwed
        // for LateSettlementAfterFailure too, and «Зарахувати» must not read «no refund pending» while this attempt is being written.
        var orderId = await _payments.FindOrderIdAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw Refused(command, DomainErrorCodes.Payment.NotFound);
        await _orders.LockOrderAsync(command.TenantId, orderId, cancellationToken).ConfigureAwait(false);

        try
        {
            return await StartAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            await _orders.AbandonUnitOfWorkAsync().ConfigureAwait(false);
            throw;
        }
    }

    private async Task<MonobankTerminalRefundStarted> StartAsync(StartMonobankTerminalRefundCommand command, CancellationToken cancellationToken)
    {
        var original = await _payments.FindAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw Refused(command, DomainErrorCodes.Payment.NotFound);

        var payee = await _orders.PayeeOfAsync(command.TenantId, original.OrderId, cancellationToken).ConfigureAwait(false);
        if (payee != command.ActingParty)
            throw Refused(command, DomainErrorCodes.Payment.ActorNotPayee, original, "the money of this order belongs to another party");

        if (original.Provider is not PaymentProvider.MonobankTerminal)
            throw Refused(command, DomainErrorCodes.Payment.RefundProviderUnsupported, original, $"the charge ran through {original.Provider}, not the terminal");

        if (original.Status is not PaymentStatus.RefundOwed)
            throw Refused(command, "payment.refund_requires_refund_owed", original, $"the charge is {original.Status}");

        if (original.PosOperationToken is not { } originalHandle)
            throw Refused(command, DomainErrorCodes.Payment.RefundProviderUnsupported, original, "the charge carries no terminal operation handle");

        var settlements = await _payments.GetByOrderAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);

        // Ruling #4 (DEC-069-A), same friendly-error fast path as SettleRefundHandler — the DB partial
        // unique index (uq_payments_pending_refund) is the authoritative guard.
        var pending = settlements.FirstOrDefault(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending);
        if (pending is not null)
            throw Refused(command, "payment.refund_already_pending", original, $"refund attempt {pending.Id} is still Pending (created {pending.CreatedAt:O})");

        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var remaining = original.RefundDueKopecks - alreadyRefunded;
        var amount = command.AmountKopecks ?? remaining;
        if (amount <= 0 || amount > remaining)
            throw Refused(command, DomainErrorCodes.Payment.RefundAmountInvalid, original, $"asked {amount} kopecks, {remaining} remain refundable");

        var connection = await _connections
            .FindAsync(payee, PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw Refused(command, DomainErrorCodes.Payment.PosProviderNotConnected, original, "the payee's terminal connection is not Connected");

        var resolved = await _credentials
            .ResolveAsync(payee, PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Decode(resolved.PlaintextCredential);

        // #6425 — the refund deeplink is keyed on the ORIGINAL charge's rrn, which monobank fills in only
        // once the statement is built. Fetched fresh here, never stored speculatively on the charge row
        // (MonobankTerminalStatusAnswer's own doc explains why nothing depends on it today): refused
        // inline rather than polled for, since there is no documented SLA for when it appears.
        var originalStatus = await _monobank.GetPaymentStatusAsync(originalHandle.Value, credential.MerchantToken, cancellationToken)
            .ConfigureAwait(false);
        if (originalStatus is not { Kind: MonobankTerminalStatusKind.Found, Rrn: { Length: > 0 } rrn })
            throw Refused(command, DomainErrorCodes.Payment.TerminalRefundRrnUnavailable, original, $"the bank answered {originalStatus?.Kind.ToString() ?? "nothing usable"} without the charge's rrn");

        var now = _clock.GetUtcNow();
        var providerOrderRef = $"{original.ProviderOrderRef}:refund:{Guid.NewGuid():N}";
        var attempt = Payment.CreateRefundAttempt(
            command.TenantId, original.OrderId, original, amount, providerOrderRef, command.Reason, now);

        var externalId = attempt.Id.Value.ToString("D");
        attempt.InitiatePosRefund(new PosOperationToken(externalId), now);

        // #4671/#5054 shape — written before the deeplink is handed out: a link the operator never opens
        // still occupies the pending-refund slot correctly (the same tap-cannot-be-reused reasoning the
        // charge already lives with).
        await _payments.AddAsync(attempt, cancellationToken).ConfigureAwait(false);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var deeplink = _deeplinks.Build(new MonobankTerminalDeeplink(
            externalId,
            credential.TerminalId,
            amount,
            command.Reason,
            $"{command.CallbackUrlBase.TrimEnd('/')}/{command.TenantId.Value:D}/{externalId}",
            command.ReturnUrlBase is { Length: > 0 } returnBase ? $"{returnBase.TrimEnd('/')}/{externalId}" : null,
            rrn));

        // #10905 — the attempt that now holds the order's pending-refund slot: which charge it reverses, how much, and that the bank's rrn was in hand.
        _logger?.LogInformation(
            "T2P refund attempt {AttemptId} started for charge {OriginalId} (order {OrderId}, tenant {TenantId}): {Amount} of {Remaining} remaining kopecks, reason {Reason}; it stays Pending until the bank's status read answers (trigger: host action).",
            attempt.Id, original.Id, original.OrderId, command.TenantId.Value, amount, remaining, command.Reason);

        return new MonobankTerminalRefundStarted(attempt.Id, deeplink);
    }

    // #10905 (audit M4) — every refusal used to be a bare throw, so a host told «not now» left no line saying which check said no. The refusal is the
    // domain error the caller already receives; this adds the line that names the charge and the reason, at Warning because it holds up money owed back.
    private InvalidOperationException Refused(StartMonobankTerminalRefundCommand command, string code, Payment? original = null, string? because = null)
    {
        _logger?.LogWarning(
            "T2P refund for charge {OriginalId} (order {OrderId}, tenant {TenantId}) refused: {Code}{Because}.",
            command.OriginalPaymentId, original?.OrderId, command.TenantId.Value, code, because is null ? string.Empty : $" — {because}");
        return new InvalidOperationException(code);
    }
}
