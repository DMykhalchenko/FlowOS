// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6407 — the host starts a monobank Tap-to-Phone charge at the desk: an in-person POS attempt is recorded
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
    private readonly InitiatePosChargeHandler _initiate;
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly IPaymentProviderCredentialResolver _credentials;
    private readonly IMonobankTerminalDeeplinkBuilder _deeplinks;

    public StartMonobankTerminalChargeHandler(
        InitiatePosChargeHandler initiate, IPaymentProviderConnectionRepository connections,
        IPaymentProviderCredentialResolver credentials, IMonobankTerminalDeeplinkBuilder deeplinks)
    {
        _initiate = initiate;
        _connections = connections;
        _credentials = credentials;
        _deeplinks = deeplinks;
    }

    public async Task<MonobankTerminalChargeStarted> HandleAsync(StartMonobankTerminalChargeCommand command, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(command.CallbackUrlBase);

        // Everything that can refuse is asked BEFORE the attempt is written: a Pending row whose link could
        // never be built would block the next attempt (a live attempt refuses) for a charge that never began.
        if (!_deeplinks.IsConfigured)
            throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalIntegratorNotConfigured);

        // The venue's connection, like every in-person rail (#4544) — asked first, so a studio that never
        // connected the terminal hears exactly that, not the resolver's generic refusal or (on a dev stand with no
        // fallback key) a credential-format error for a credential it never entered.
        var connection = await _connections
            .FindAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        if (connection is not { Status: PaymentProviderConnectionStatus.Connected })
            throw new InvalidOperationException("payment.pos_provider_not_connected");

        // The terminal id lives inside the encrypted credential; decoded here, at the one place that needs it.
        var resolved = await _credentials
            .ResolveAsync(ConnectionOwner.Studio(command.TenantId), PaymentProvider.MonobankTerminal, cancellationToken)
            .ConfigureAwait(false);
        var credential = MonobankTerminalCredential.Decode(resolved.PlaintextCredential);

        var paymentId = await _initiate.HandleAsync(
            new InitiatePosChargeCommand(
                command.TenantId, command.ClientId, command.OrderId, command.AmountKopecks, command.Description,
                Token: null, command.ClientDisplayName, PaymentProvider.MonobankTerminal),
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
}
