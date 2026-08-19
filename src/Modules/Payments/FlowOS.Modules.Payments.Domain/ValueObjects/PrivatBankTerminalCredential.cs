// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// The PLAINTEXT PrivatBank Terminal (NFC POS) credential pair — the merchant client id (<c>clid</c>) and
/// the request-signing key issued in «Приват24 для бізнесу» (#2870). Unlike the single-secret providers
/// (Monobank token, LiqPay key), the app-to-app NFC POS API signs every request with BOTH values, so the
/// pair is carried through the existing single-column <see cref="ProviderCredential"/> by encoding it into
/// one opaque string: Application encrypts the encoded string, Infrastructure decodes it back to the pair
/// only at the outbound call site. The Domain never persists it in the clear, and <see cref="ToString"/>
/// is redacted so an accidental log/interpolation can't leak the signing key.
/// </summary>
public readonly record struct PrivatBankTerminalCredential
{
    public string Clid { get; }
    public string SigningKey { get; }

    private PrivatBankTerminalCredential(string clid, string signingKey)
    {
        Clid = clid;
        SigningKey = signingKey;
    }

    /// <summary>Both parts are required — a POS provider with a missing clid or key is not a valid connection.</summary>
    public static PrivatBankTerminalCredential Create(string clid, string signingKey)
    {
        if (string.IsNullOrWhiteSpace(clid) || string.IsNullOrWhiteSpace(signingKey))
            throw new InvalidOperationException("payment.privatbank_credential_invalid");

        return new PrivatBankTerminalCredential(clid.Trim(), signingKey.Trim());
    }

    /// <summary>The single opaque plaintext string carried through <see cref="ProviderCredential"/>.</summary>
    public string Encode() => JsonSerializer.Serialize(new Payload(Clid, SigningKey));

    /// <summary>Decode the plaintext back to the pair at the outbound call site. Throws the same
    /// domain error as <see cref="Create"/> if the stored value is malformed or missing a part.</summary>
    public static PrivatBankTerminalCredential Decode(string encoded)
    {
        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(encoded);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("payment.privatbank_credential_invalid");
        }

        if (payload is null)
            throw new InvalidOperationException("payment.privatbank_credential_invalid");

        return Create(payload.Clid ?? string.Empty, payload.SigningKey ?? string.Empty);
    }

    public override string ToString() => "[REDACTED]";

    private sealed record Payload(string? Clid, string? SigningKey);
}
