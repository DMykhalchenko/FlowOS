// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// The opaque PrivatBank «Термінал» (NFC POS) operation token issued by <c>token.php</c> and used to poll
/// the operation result (<c>check.php</c>) and to reverse it (<c>reverse.php</c>), #2872. It identifies the
/// in-flight in-person charge across the app-to-app round-trip, so it is persisted on the Payment — but it
/// is a JWT, so <see cref="ToString"/> is redacted to keep an accidental log/interpolation from leaking it
/// (mirrors <see cref="ProviderToken"/> / <see cref="ProviderCredential"/>); read <see cref="Value"/> at
/// the outbound call site.
/// </summary>
public readonly record struct PosOperationToken(string Value)
{
    public override string ToString() => "[REDACTED]";
}
