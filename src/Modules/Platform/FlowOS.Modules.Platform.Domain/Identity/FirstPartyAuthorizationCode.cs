// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Identity;

// ADR-0032 §1-3: the code the system browser brings back to the shell. One use, 60 seconds, bound to the person who signed in, the client, the
// registered redirect address and the PKCE challenge, and to the account's security stamp at that moment. Only its hash is stored.
public sealed class FirstPartyAuthorizationCode : IPlatformOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    // base64url of a SHA-256 hash.
    public const int ChallengeLength = 43;

    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string ClientId { get; private set; } = string.Empty;
    public string RedirectUri { get; private set; } = string.Empty;
    public string CodeChallenge { get; private set; } = string.Empty;
    public string SecurityStamp { get; private set; } = string.Empty;
    public string Hash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    private FirstPartyAuthorizationCode() { }

    public static (FirstPartyAuthorizationCode Code, string Value) Issue(
        PlatformActorId actorId, string clientId, string redirectUri, string codeChallenge, string securityStamp, DateTimeOffset now)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(clientId);
        ArgumentException.ThrowIfNullOrWhiteSpace(redirectUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(securityStamp);
        if (codeChallenge?.Length != ChallengeLength)
            throw new ArgumentException("A PKCE S256 challenge is 43 characters.", nameof(codeChallenge));

        var secret = FirstPartySecret.New(FirstPartySecret.CodePrefix);
        var code = new FirstPartyAuthorizationCode
        {
            Id = Guid.NewGuid(),
            ActorId = actorId,
            ClientId = clientId,
            RedirectUri = redirectUri,
            CodeChallenge = codeChallenge,
            SecurityStamp = securityStamp,
            Hash = secret.Hash,
            ExpiresAt = now + Lifetime,
        };
        return (code, secret.Value);
    }

    // One refusal for every reason: the caller learns nothing about which part was wrong. A code is spent only by a redemption that succeeds,
    // so a wrong verifier does not burn it, and the right one still has its 60 seconds (the attacker has no way to read the challenge back).
    public bool TryRedeem(string clientId, string redirectUri, string codeVerifier, DateTimeOffset now)
    {
        var matches = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(FirstPartySecret.ChallengeOf(codeVerifier ?? string.Empty)), Encoding.ASCII.GetBytes(CodeChallenge));
        if (!matches || UsedAt is not null || now >= ExpiresAt
            || !string.Equals(clientId, ClientId, StringComparison.Ordinal)
            || !string.Equals(redirectUri, RedirectUri, StringComparison.Ordinal))
            return false;

        UsedAt = now;
        return true;
    }
}
