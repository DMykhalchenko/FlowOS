// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// The PLAINTEXT LiqPay credential pair — the merchant private (signing) key and the public key LiqPay
/// requires in every checkout payload (#3392). Carried through the existing single-column
/// <see cref="ProviderCredential"/> the same way <see cref="PrivatBankTerminalCredential"/> packs its
/// two-part secret: Application encrypts the encoded string, Infrastructure decodes it back to the pair
/// only at the outbound call site. <see cref="ToString"/> is redacted so an accidental log/interpolation
/// can't leak the private key.
/// </summary>
public readonly record struct LiqPayCredential
{
    public string PrivateKey { get; }
    public string PublicKey { get; }

    private LiqPayCredential(string privateKey, string publicKey)
    {
        PrivateKey = privateKey;
        PublicKey = publicKey;
    }

    /// <summary>Both parts are required — a checkout built without a public key is the exact defect #3392 exists to close.</summary>
    public static LiqPayCredential Create(string privateKey, string publicKey)
    {
        if (string.IsNullOrWhiteSpace(privateKey) || string.IsNullOrWhiteSpace(publicKey))
            throw new InvalidOperationException("payment.liqpay_credential_invalid");

        return new LiqPayCredential(privateKey.Trim(), publicKey.Trim());
    }

    /// <summary>
    /// #3881 — the prefix that makes a seeded credential SAY it is not a credential. The demo tenants
    /// connect LiqPay so the pay path can be walked at all, and a real anonymous visitor reaches them
    /// through the ordinary public catalog: with an ordinary-looking key the checkout form generated,
    /// posted, and LiqPay — not FlowOS — reported the failure, on liqpay.ua, in Ukrainian, as
    /// `public_key_not_found`, with no way back into the app.
    ///
    /// A SHAPE check was rejected: a real key's format is LiqPay's to change, and `sandbox_` is one of
    /// its own live modes, so either rule risks refusing a studio's real money to catch a fixture. A
    /// declared marker cannot: a key is a placeholder only if it says so in a string no issued key
    /// contains.
    /// </summary>
    public const string PlaceholderPrefix = "flowos_placeholder_";

    /// <summary>
    /// A credential for a seeded demo tenant. <paramref name="label"/> only distinguishes one fixture
    /// from another in the stored row; nothing reads it.
    /// </summary>
    public static LiqPayCredential Placeholder(string label)
        => Create($"{PlaceholderPrefix}{label}_private", $"{PlaceholderPrefix}{label}_public");

    /// <summary>
    /// Whether a public key is a seeded placeholder. Takes the key rather than the pair because the
    /// checkout path holds a <c>ResolvedProviderCredential</c>, not this type, at the point it must refuse.
    /// </summary>
    public static bool IsPlaceholderKey(string? publicKey)
        => publicKey is not null && publicKey.StartsWith(PlaceholderPrefix, StringComparison.Ordinal);

    /// <summary>The prefix LiqPay gives the key pair of an account in test mode.</summary>
    public const string SandboxPrefix = "sandbox_";

    /// <summary>
    /// #10997 — whether a public key is one of LiqPay's test keys. For TELLING the studio only: nothing is refused on it,
    /// for the reason <see cref="PlaceholderPrefix"/> gives.
    /// </summary>
    public static bool IsSandboxKey(string? publicKey)
        => publicKey is not null && publicKey.StartsWith(SandboxPrefix, StringComparison.Ordinal);

    /// <summary>The single opaque plaintext string carried through <see cref="ProviderCredential"/>.</summary>
    public string Encode() => JsonSerializer.Serialize(new Payload(PrivateKey, PublicKey));

    /// <summary>
    /// Decode the plaintext back to the pair at the outbound call site. A connection made before #3392
    /// stored the bare private key (no public key concept existed yet) — that legacy value is not valid
    /// JSON, so it is treated as private-key-only with an empty PublicKey instead of throwing here;
    /// <c>GenerateLiqPayCheckoutHandler</c> is what refuses the checkout for a missing public key, with an
    /// error the studio owner can act on (reconnect), not a decode-time crash on an old row.
    /// </summary>
    public static LiqPayCredential Decode(string encoded)
    {
        try
        {
            var payload = JsonSerializer.Deserialize<Payload>(encoded);
            if (payload is { PrivateKey: not null })
                return new LiqPayCredential(payload.PrivateKey, payload.PublicKey ?? string.Empty);
        }
        catch (JsonException)
        {
            // Legacy pre-#3392 shape: the bare private key, not a JSON pair. Fall through below.
        }

        return new LiqPayCredential(encoded, string.Empty);
    }

    public override string ToString() => "[REDACTED]";

    private sealed record Payload(string? PrivateKey, string? PublicKey);
}
