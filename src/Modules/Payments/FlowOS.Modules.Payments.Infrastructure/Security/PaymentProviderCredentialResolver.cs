// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure.Security;

public sealed class PaymentProviderCredentialResolver : IPaymentProviderCredentialResolver
{
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<PaymentProviderCredentialResolver> _logger;

    public PaymentProviderCredentialResolver(
        IPaymentProviderConnectionRepository connections,
        ICredentialEncryptionService encryption,
        IConfiguration configuration,
        IHostEnvironment environment,
        ILogger<PaymentProviderCredentialResolver> logger)
    {
        _connections = connections;
        _encryption = encryption;
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
    }

    public async Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindAsync(owner, provider, cancellationToken).ConfigureAwait(false);

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
        {
            // Decrypted with the OWNER THE ROW ITSELF CARRIES, not with the owner that was asked for. The two
            // agree on every path today, and the row is the authority if they ever stop agreeing: a
            // credential belongs to whoever stored it, and decrypting under a caller-supplied identity is
            // how a lookup bug turns into an unreadable credential rather than an empty result.
            var plaintext = _encryption.Decrypt(connection.CredentialRef.CipherText, connection.Owner);

            // #3392 — LiqPay packs private+public key into one opaque string (LiqPayCredential.Encode),
            // the same trick PrivatBankTerminalCredential and MonobankTerminalCredential use for their
            // two-part secrets. Every other provider's plaintext is returned as-is (the terminal pairs are
            // decoded at their own outbound call sites).
            if (provider == PaymentProvider.LiqPay)
            {
                var pair = LiqPayCredential.Decode(plaintext);
                return new ResolvedProviderCredential(pair.PrivateKey, IsPlatformFallback: false, PublicKey: pair.PublicKey);
            }

            return new ResolvedProviderCredential(plaintext, IsPlatformFallback: false);
        }

        // A connection row exists but was explicitly disconnected — never silently fall back to the
        // platform-wide credential, that would bypass the tenant's own disconnect action.
        if (connection is { Status: PaymentProviderConnectionStatus.Disconnected })
            throw new InvalidOperationException("payment.provider_not_connected");

        // No per-tenant connection row at all — non-merchant environments only (ADR-0009: merchant
        // eligibility binds to a UA-registered legal entity, so the platform-wide config value is never
        // a real studio's revenue path). #3430 — the "not a real merchant" claim was previously only a
        // log line and a comment; enforced by code here instead, because it is true only as long as the
        // platform config holds non-merchant keys, and nothing stopped that pair from being completed.
        // Refuse in the environments that actually reach real money (Staging, Production) rather than
        // trust the caller to keep the config non-merchant — Development, Demo, and synthetic test-host
        // environment names all legitimately rely on this fallback and stay allowed.
        if (_environment.IsStaging() || _environment.IsProduction())
            throw new InvalidOperationException("payment.provider_not_connected");

        _logger.LogWarning(
            "Payments: owner {OwnerKind}/{OwnerId} has no {Provider} connection — using platform-wide fallback credential (not a real merchant per ADR-0009)",
            owner.Kind, owner.Id, provider);

        var configKey = provider switch
        {
            PaymentProvider.Monobank => "Monobank:Token",
            PaymentProvider.LiqPay => "LiqPay:PrivateKey",
            // #2870 — the dev/demo fallback carries the encoded clid+key pair as one string, same shape
            // the tenant connection stores (PrivatBankTerminalCredential.Encode). Never a real merchant.
            PaymentProvider.PrivatBankTerminal => "PrivatBankTerminal:Credential",
            // #6406 — same convention: the encoded merchant-token + MT terminal id (MonobankTerminalCredential.Encode).
            PaymentProvider.MonobankTerminal => "MonobankTerminal:Credential",
            _ => throw new InvalidOperationException("payment.provider_not_supported"),
        };

        if (provider == PaymentProvider.LiqPay)
            return new ResolvedProviderCredential(_configuration[configKey] ?? string.Empty, IsPlatformFallback: true, PublicKey: _configuration["LiqPay:PublicKey"]);

        return new ResolvedProviderCredential(_configuration[configKey] ?? string.Empty, IsPlatformFallback: true);
    }
}
