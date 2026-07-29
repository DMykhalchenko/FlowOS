using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Payments.Infrastructure.Security;

public sealed class PaymentProviderCredentialResolver : IPaymentProviderCredentialResolver
{
    private readonly IPaymentProviderConnectionRepository _connections;
    private readonly ICredentialEncryptionService _encryption;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PaymentProviderCredentialResolver> _logger;

    public PaymentProviderCredentialResolver(
        IPaymentProviderConnectionRepository connections,
        ICredentialEncryptionService encryption,
        IConfiguration configuration,
        ILogger<PaymentProviderCredentialResolver> logger)
    {
        _connections = connections;
        _encryption = encryption;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<ResolvedProviderCredential> ResolveAsync(TenantId tenantId, PaymentProvider provider, CancellationToken cancellationToken)
    {
        var connection = await _connections.FindAsync(tenantId, provider, cancellationToken).ConfigureAwait(false);

        if (connection is { Status: PaymentProviderConnectionStatus.Connected })
        {
            var plaintext = _encryption.Decrypt(connection.CredentialRef.CipherText, tenantId);

            // #3392 — LiqPay packs private+public key into one opaque string (LiqPayCredential.Encode),
            // the same trick PrivatBankTerminalCredential uses for its two-part secret. Every other
            // provider's plaintext is the credential itself.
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

        // No per-tenant connection row at all — dev/demo fallback only (ADR-0009: merchant eligibility
        // binds to a UA-registered legal entity, so the platform-wide config value is never a real
        // studio's revenue path). Logged distinctly so it is never mistaken for a real merchant.
        _logger.LogWarning(
            "Payments: tenant {TenantId} has no {Provider} connection — using platform-wide fallback credential (dev/demo only, not a real merchant per ADR-0009)",
            tenantId.Value, provider);

        var configKey = provider switch
        {
            PaymentProvider.Monobank => "Monobank:Token",
            PaymentProvider.LiqPay => "LiqPay:PrivateKey",
            // #2870 — the dev/demo fallback carries the encoded clid+key pair as one string, same shape
            // the tenant connection stores (PrivatBankTerminalCredential.Encode). Never a real merchant.
            PaymentProvider.PrivatBankTerminal => "PrivatBankTerminal:Credential",
            _ => throw new InvalidOperationException("payment.provider_not_supported"),
        };

        if (provider == PaymentProvider.LiqPay)
            return new ResolvedProviderCredential(_configuration[configKey] ?? string.Empty, IsPlatformFallback: true, PublicKey: _configuration["LiqPay:PublicKey"]);

        return new ResolvedProviderCredential(_configuration[configKey] ?? string.Empty, IsPlatformFallback: true);
    }
}
