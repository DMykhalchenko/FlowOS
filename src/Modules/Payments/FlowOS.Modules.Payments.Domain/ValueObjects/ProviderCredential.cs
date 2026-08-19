// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// Opaque, already-encrypted provider credential (monobank X-Token / LiqPay private key ciphertext).
/// The Domain layer never sees plaintext — Application encrypts before constructing this VO, and
/// Infrastructure decrypts only at the outbound call site. ToString is redacted so an accidental
/// interpolation/log call can never leak the ciphertext, which itself is meaningless without the
/// tenant-scoped data-protection key.
/// </summary>
public readonly record struct ProviderCredential(string CipherText)
{
    public override string ToString() => "[REDACTED]";
}
