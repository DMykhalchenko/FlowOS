// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6425 — the T2P sibling of SettleRefundCommand: a monobank Tap-to-Phone refund is a desk handoff, not a
// server-to-server provider call, so it does not go through IRefundProviderRegistry (which the charge
// already proved doesn't fit this rail either — #6407 gave the charge its own Start/Confirm pair instead
// of an IChargeProvider). The host-facing "Повернути" entry point dispatches here on Payment.Provider ==
// MonobankTerminal, the same seam SettleRefundHandler's `_refundProviders.For(original.Provider)` is for
// every other rail.
//
// The refund attempt's own operation handle settles later, via ConfirmMonobankTerminalRefundCommand — the
// bank's authenticated status read is the only evidence (INV-PAY-023/INV-PAY-024), never this call's own
// return.
public sealed record StartMonobankTerminalRefundCommand(
    TenantId TenantId,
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
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalApiClient _monobank;
    private readonly IMonobankTerminalDeeplinkBuilder _deeplinks;
    private readonly TimeProvider _clock;

    public StartMonobankTerminalRefundHandler(
        IPaymentRepository payments, IPaymentProviderConnectionRepository connections,
        IPaymentProviderCredentialResolver credentials, IMonobankTerminalApiClient monobank,
        IMonobankTerminalDeeplinkBuilder deeplinks, TimeProvider? clock = null)
    {
        _payments = payments;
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
            throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalIntegratorNotConfigured);

        var original = await _payments.FindAsync(command.OriginalPaymentId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Payment.NotFound);

        if (original.Provider is not PaymentProvider.MonobankTerminal)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundProviderUnsupported);

        if (original.Status is not PaymentStatus.RefundOwed)
            throw new InvalidOperationException("payment.refund_requires_refund_owed");

        if (original.PosOperationToken is not { } originalHandle)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundProviderUnsupported);

        var settlements = await _payments.GetByOrderAsync(original.OrderId, command.TenantId, cancellationToken).ConfigureAwait(false);

        // Ruling #4 (DEC-069-A), same friendly-error fast path as SettleRefundHandler — the DB partial
        // unique index (uq_payments_pending_refund) is the authoritative guard.
        if (settlements.Any(p => p.Kind is SettlementKind.Refund && p.Status is PaymentStatus.Pending))
            throw new InvalidOperationException("payment.refund_already_pending");

        var alreadyRefunded = RefundLedger.AlreadyRefunded(original, settlements);
        var remaining = original.AmountKopecks - alreadyRefunded;
        var amount = command.AmountKopecks ?? remaining;
        if (amount <= 0 || amount > remaining)
            throw new InvalidOperationException(DomainErrorCodes.Payment.RefundAmountInvalid);

        var connection = await _connections
            .FindAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException(DomainErrorCodes.Payment.PosProviderNotConnected);

        var resolved = await _credentials
            .ResolveAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Decode(resolved.PlaintextCredential);

        // #6425 — the refund deeplink is keyed on the ORIGINAL charge's rrn, which monobank fills in only
        // once the statement is built. Fetched fresh here, never stored speculatively on the charge row
        // (MonobankTerminalStatusAnswer's own doc explains why nothing depends on it today): refused
        // inline rather than polled for, since there is no documented SLA for when it appears.
        var originalStatus = await _monobank.GetPaymentStatusAsync(originalHandle.Value, credential.MerchantToken, cancellationToken)
            .ConfigureAwait(false);
        if (originalStatus is not { Kind: MonobankTerminalStatusKind.Found, Rrn: { Length: > 0 } rrn })
            throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalRefundRrnUnavailable);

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

        return new MonobankTerminalRefundStarted(attempt.Id, deeplink);
    }
}
