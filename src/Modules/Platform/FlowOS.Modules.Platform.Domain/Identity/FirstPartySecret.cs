// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §3: the ADR-0028 token shape (256 random bits, base64url, a type prefix, only the SHA-256 hash stored, the plain value shown once),
// with prefixes that tell a first-party token from a developer's. Declared here and not borrowed from DeveloperPlatform: a module does not
// reference a sibling's internals.
public sealed record FirstPartySecret(string Value, string Hash)
{
    public const string CodePrefix = "fos_fc_";
    public const string AccessPrefix = "fos_ft_";
    public const string RefreshPrefix = "fos_fr_";

    public const int HashLength = 64;

    public static FirstPartySecret New(string prefix)
    {
        var value = prefix + Base64Url(RandomNumberGenerator.GetBytes(32));
        return new FirstPartySecret(value, HashOf(value));
    }

    public static string HashOf(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    // PKCE S256 (RFC 7636): base64url(SHA-256(verifier)).
    public static string ChallengeOf(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public override string ToString() => "***";

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
