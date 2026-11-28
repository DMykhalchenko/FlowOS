// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6407 — the order's payee starts a monobank Tap-to-Phone charge: an in-person POS attempt is recorded
// (InitiatePosCharge, the monobank terminal as provider, the new PaymentId as the operation handle), and the
// universal link that opens «Термінал by mono» on the operator's phone is returned for the Web layer to open.
// Nothing here settles anything — the bank's answer does (#6408).
//
// The callback and return bases come from the Web caller, which alone knows the public origin (the same way
// CreateMonobankInvoiceCommand takes its WebHookUrl). The handler appends `/{tenantId}/{paymentId}` to the
// callback base — the endpoint resolves the payment tenant-scoped from exactly that pair (#6408) — and
// `/{paymentId}` to the return base, whose page runs inside the host's own session.
public sealed record StartMonobankTerminalChargeCommand(
    TenantId TenantId,
    ConnectionOwner ActingParty,
    PaymentClientId ClientId,
    string OrderId,
    long AmountKopecks,
    string Description,
    string CallbackUrlBase,
    string? ReturnUrlBase = null,
    string? ClientDisplayName = null);

public sealed record MonobankTerminalChargeStarted(PaymentId PaymentId, string DeeplinkUrl);

public sealed class StartMonobankTerminalChargeHandler
{
    // #6408 — how long a Pending attempt monobank still calls pending (or has not seen) is left alone before a new
    // attempt replaces it. The docs put a finished operation's final state "within seconds"; two minutes covers an
    // operator still tapping the card, and is the ceiling monobank itself suggests for polling one payment.
    public static readonly TimeSpan RetryWindow = TimeSpan.FromMinutes(2);

    private readonly InitiatePosChargeHandler _initiate;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalDeeplinkBuilder _deeplinks;
    private readonly IPaymentRepository _payments;
    private readonly OrderProvisioner _orders;
    private readonly ConfirmTerminalChargeHandler _confirm;
    private readonly TimeProvider _clock;

    public StartMonobankTerminalChargeHandler(
        InitiatePosChargeHandler initiate, IPaymentProviderConnectionRepository connections,
        IPaymentProviderCredentialResolver credentials, IMonobankTerminalDeeplinkBuilder deeplinks,
        IPaymentRepository payments, OrderProvisioner orders, ConfirmTerminalChargeHandler confirm,
        TimeProvider? clock = null)
    {
        _initiate = initiate;
        _connections = connections;
        _credentials = credentials;
        _deeplinks = deeplinks;
        _payments = payments;
        _orders = orders;
        _confirm = confirm;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<MonobankTerminalChargeStarted> HandleAsync(StartMonobankTerminalChargeCommand command, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.CallbackUrlBase);

        // Everything that can refuse is asked BEFORE the attempt is written: a Pending row whose link could
        // never be built would block the next attempt (a live attempt refuses) for a charge that never began.
        if (!_deeplinks.IsConfigured)
            throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalIntegratorNotConfigured);

        // INV-PAY-040 — asked before anything touches the bank: resolving a live attempt below can settle it.
        var existing = await _orders.FindAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        existing?.EnsureActedOnBy(command.ActingParty);

        // D52-X49 (#11727) — the payee's own connection. Asked first, so a party that never connected the terminal hears
        // exactly that, not the resolver's generic refusal or (on a dev stand with no fallback key) a credential-format
        // error for a credential it never entered.
        var connection = await _connections
            .FindAsync(command.ActingParty, PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException(DomainErrorCodes.Payment.PosProviderNotConnected);

        // The terminal id lives inside the encrypted credential; decoded here, at the one place that needs it.
        var resolved = await _credentials
            .ResolveAsync(command.ActingParty, PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Decode(resolved.PlaintextCredential);

        var supersedes = await ResolveTheLiveAttemptAsync(command, cancellationToken).ConfigureAwait(false);

        var paymentId = await _initiate.HandleAsync(
            new InitiatePosChargeCommand(
                command.TenantId, command.ActingParty, command.ClientId, command.OrderId, command.AmountKopecks, command.Description,
                Token: null, command.ClientDisplayName, PaymentProvider.MonobankTerminal, supersedes),
            cancellationToken).ConfigureAwait(false);

        var externalId = paymentId.Value.ToString("D");
        var deeplink = _deeplinks.Build(new MonobankTerminalDeeplink(
            externalId,
            credential.TerminalId,
            command.AmountKopecks,
            command.Description,
            $"{command.CallbackUrlBase.TrimEnd('/')}/{command.TenantId.Value:D}/{externalId}",
            command.ReturnUrlBase is { Length: > 0 } returnBase ? $"{returnBase.TrimEnd('/')}/{externalId}" : null));

        return new MonobankTerminalChargeStarted(paymentId, deeplink);
    }

    // #6408 — a used monobank link cannot be reused, so the operator's next tap must be able to replace a Pending
    // attempt instead of being refused until the 24h expiry. The attempt is first put to the bank: settled or failed
    // is recorded (and a settled order then refuses the new attempt through EnsureChargeable). Only a CONCLUSIVE
    // "still pending" or "never seen", on an attempt older than the retry window, lets a new one replace it — named
    // as Supersedes and expired by InitiatePosCharge after its own refusals, in the SAME SaveChanges as the new
    // attempt, so the seat-release consumer, which waits while a sibling attempt is Pending, never sees the expiry
    // alone, and a refused start (a settled order, an over-charge) expires nothing. An inconclusive read never
    // supersedes anything: a suppressed or failed read says nothing about a payment that may have just succeeded.
    private async Task<PaymentId?> ResolveTheLiveAttemptAsync(StartMonobankTerminalChargeCommand command, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(command.TenantId, command.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return null;

        var attempts = await _payments.GetByOrderAsync(order.Id, command.TenantId, cancellationToken).ConfigureAwait(false);
        var live = attempts.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, command.OrderId));
        if (live is not { Status: PaymentStatus.Pending, Provider: PaymentProvider.MonobankTerminal })
            return null;

        var outcome = await _confirm.HandleAsync(new ConfirmTerminalChargeCommand(command.TenantId, live.Id), cancellationToken)
            .ConfigureAwait(false);

        switch (outcome)
        {
            case TerminalChargeOutcome.Completed or TerminalChargeOutcome.Failed or TerminalChargeOutcome.AlreadyResolved:
                return null;
            case TerminalChargeOutcome.Pending or TerminalChargeOutcome.NotFound
                when _clock.GetUtcNow() - live.CreatedAt >= RetryWindow:
                return live.Id;
            default:
                throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalChargeInProgress);
        }
    }
}
