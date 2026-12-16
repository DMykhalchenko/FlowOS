// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// DEC-095/ADR-0019 (#4545) — asks by OWNER. A caller that means the studio says so
// (ConnectionOwner.Studio(tenantId)) rather than having it assumed for them.
public sealed record GetPaymentProviderConnectionsQuery(ConnectionOwner Owner);

public sealed class GetPaymentProviderConnectionsQueryHandler
{
    private readonly IPaymentProviderConnectionRepository _repository;
    // #6427 — optional so every existing manual `new GetPaymentProviderConnectionsQueryHandler(repo)` (a
    // couple of tests) keeps compiling unchanged; DI always supplies the real one (registered alongside
    // this handler in PaymentsInfrastructureExtensions), so production reads always resolve TerminalId.
    private readonly ICredentialEncryptionService? _encryption;

    public GetPaymentProviderConnectionsQueryHandler(
        IPaymentProviderConnectionRepository repository, ICredentialEncryptionService? encryption = null)
    {
        _repository = repository;
        _encryption = encryption;
    }

    public async Task<IReadOnlyList<PaymentProviderConnectionDto>> HandleAsync(GetPaymentProviderConnectionsQuery query, CancellationToken cancellationToken)
    {
        var connections = await _repository.GetByOwnerAsync(query.Owner, cancellationToken).ConfigureAwait(false);
        return connections.Select(c =>
        {
            var publicKey = ResolveLiqPayPublicKey(c);
            return PaymentProviderConnectionDto.From(
                c, ResolveTerminalId(c), LiqPayCredential.IsPlaceholderKey(publicKey),
                c.Provider == PaymentProvider.LiqPay && c.Status == PaymentProviderConnectionStatus.Connected
                    && (c.TestModeSeenAt is not null || LiqPayCredential.IsSandboxKey(publicKey)));
        }).ToList();
    }

    // #6427 — the connected state shows the MT terminal id (docs/ui/pages/admin/settings/spec.md), decoded
    // here rather than carried anywhere else: the merchant token itself never leaves this method
    // (INV-PAY-010), and every other provider's credential stays exactly as opaque as before.
    private string? ResolveTerminalId(PaymentProviderConnection c)
    {
        if (_encryption is null || c.Provider != PaymentProvider.MonobankTerminal || c.Status != PaymentProviderConnectionStatus.Connected)
            return null;

        try
        {
            var plaintext = _encryption.Decrypt(c.CredentialRef.CipherText, c.Owner);
            return MonobankTerminalCredential.Decode(plaintext).TerminalId;
        }
        catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
        {
            // A malformed stored credential must not take the whole settings tab down — the status row
            // simply omits the id.
            return null;
        }
    }

    // #6668 / #10997 — the public key of a connected LiqPay credential, read for two flags (a seeded demo placeholder, a
    // test key); only the flags leave the query (INV-PAY-010). A seeded demo tenant's connection is Connected but its
    // checkout refuses (#3881), so the booking surfaces must not offer «pay now» against it.
    private string? ResolveLiqPayPublicKey(PaymentProviderConnection c)
    {
        if (_encryption is null || c.Provider != PaymentProvider.LiqPay || c.Status != PaymentProviderConnectionStatus.Connected)
            return null;

        try
        {
            return LiqPayCredential.Decode(_encryption.Decrypt(c.CredentialRef.CipherText, c.Owner)).PublicKey;
        }
        catch (Exception ex) when (ex is InvalidOperationException or CryptographicException)
        {
            // A malformed or unreadable stored credential raises neither flag — the checkout refuses it on its own terms.
            return null;
        }
    }
}
