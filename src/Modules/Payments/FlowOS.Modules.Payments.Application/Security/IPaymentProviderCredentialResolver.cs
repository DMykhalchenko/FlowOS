// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Security;

public sealed record ResolvedProviderCredential(string PlaintextCredential, bool IsPlatformFallback, string? PublicKey = null);

/// <summary>
/// Resolves the plaintext credential to use for a tenant+provider checkout/callback call.
/// Prefers the tenant's own PaymentProviderConnection (#2345); falls back to the platform-wide
/// Monobank:Token/LiqPay:PrivateKey config value only when no per-tenant connection row exists —
/// a dev/demo path only, not a real-studio revenue path per ADR-0009.
/// </summary>
public interface IPaymentProviderCredentialResolver
{
    // DEC-095/ADR-0019 (#4545) — resolves by OWNER. Callers on the payment path pass
    // ConnectionOwner.Studio(tenantId), which is today's routing unchanged; #4544 makes them pass the
    // event's owner instead.
    Task<ResolvedProviderCredential> ResolveAsync(ConnectionOwner owner, PaymentProvider provider, CancellationToken cancellationToken);
}
