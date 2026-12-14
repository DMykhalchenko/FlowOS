// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

// ADR-0028 §1: 256 random bits, base64url, with a type prefix. Only the SHA-256 hash is stored; the plain value is shown once.
public sealed record OpaqueSecret(string Value, string Hash)
{
    public const string CodePrefix = "fos_ac_";
    public const string AccessPrefix = "fos_at_";
    public const string RefreshPrefix = "fos_rt_";
    public const string ClientSecretPrefix = "fos_cs_";

    public const int HashLength = 64;

    public static OpaqueSecret New(string prefix)
    {
        var value = prefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        return new OpaqueSecret(value, HashOf(value));
    }

    public static string HashOf(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // PKCE S256 (RFC 7636): base64url(SHA-256(verifier)).
    public static string ChallengeOf(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public override string ToString() => "***";

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
