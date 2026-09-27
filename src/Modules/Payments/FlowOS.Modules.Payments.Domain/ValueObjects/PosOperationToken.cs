// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// The in-person terminal operation's correlation handle, persisted on the Payment across the app-to-app
/// round-trip. Either PROVIDER-issued — PrivatBank «Термінал»'s <c>token.php</c> JWT, used to poll
/// <c>check.php</c> and to <c>reverse.php</c> (#2872) — or INTEGRATOR-minted — monobank Tap-to-Phone's deeplink
/// <c>id</c>, which FlowOS generates (the PaymentId) and later asks monobank's status read about (#6407/#6408).
/// <see cref="ToString"/> is redacted so an accidental log/interpolation cannot leak a provider JWT (mirrors
/// <see cref="ProviderToken"/> / <see cref="ProviderCredential"/>); read <see cref="Value"/> at the outbound call site.
/// </summary>
public readonly record struct PosOperationToken(string Value)
{
    public override string ToString() => "[REDACTED]";
}
