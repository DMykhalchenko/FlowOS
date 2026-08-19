// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// Opaque provider-issued token identifying a saved card for future off-session charges (Monobank
/// walletData.cardToken / LiqPay token). Never the PAN itself — redacted ToString so an accidental
/// interpolation or log call can never leak it (mirrors ProviderCredential).
/// </summary>
public readonly record struct ProviderToken(string Value)
{
    public override string ToString() => "[REDACTED]";
}
