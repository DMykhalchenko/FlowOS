// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// Platform-local LiqPay HMAC-SHA1 signing (#3180c). Deliberately NOT the Payments module's
// LiqPaySignatureService: platform billing is a separate context that shares no code path or credential
// with client→studio payments (AGENTS.md / the #3180 design). The algorithm is externally dictated by
// LiqPay v3 (base64(SHA1(privateKey + data + privateKey))), so this ~15-line pure crypto is mirrored, not
// referenced. Stateless; the private key is passed per call, never held.
public static class LiqPayBillingSignature
{
    public static string Compute(string data, string privateKey)
    {
        if (string.IsNullOrWhiteSpace(privateKey))
            throw new InvalidOperationException("platform.billing.provider_not_configured");

        var raw = privateKey + data + privateKey;
        // Workaround: LiqPay v3 mandates SHA1 for signatures — externally dictated, not our choice.
#pragma warning disable CA5350
        var hash = SHA1.HashData(Encoding.UTF8.GetBytes(raw));
#pragma warning restore CA5350
        return Convert.ToBase64String(hash);
    }

    public static bool Verify(string data, string signature, string privateKey)
        => Compute(data, privateKey) == signature;

    public static string EncodeData(object payload)
    {
        var json = JsonSerializer.Serialize(payload, EncodeOptions);
        return Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
    }

    private static readonly JsonSerializerOptions EncodeOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
}
