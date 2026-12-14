// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

// ADR-0028 §2–§3: one use, 60 seconds, bound to the installation the consent made, the PKCE challenge and the redirect address.
public sealed class AuthorizationCode : ITenantOwned
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    // base64url of a SHA-256 hash.
    public const int ChallengeLength = 43;

    public AuthorizationCodeId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public AppInstallationId InstallationId { get; private set; }
    public string Hash { get; private set; } = string.Empty;
    public string CodeChallenge { get; private set; } = string.Empty;
    public string RedirectUri { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? UsedAt { get; private set; }

    private AuthorizationCode() { }

    public static (AuthorizationCode Code, string Value) Issue(
        TenantAppInstallation installation, AppRegistration app, string redirectUri, string codeChallenge, DateTimeOffset now)
    {
        if (!installation.IsLive || installation.AppId != app.Id)
            throw new InvalidOperationException("developer_platform.installation_revoked");
        if (app.RedirectUri is null || !string.Equals(app.RedirectUri, redirectUri, StringComparison.Ordinal))
            throw new InvalidOperationException("developer_platform.redirect_uri_invalid");
        if (codeChallenge?.Length != ChallengeLength)
            throw new InvalidOperationException("developer_platform.grant_invalid");

        var secret = OpaqueSecret.New(OpaqueSecret.CodePrefix);
        var code = new AuthorizationCode
        {
            Id = AuthorizationCodeId.New(),
            TenantId = installation.TenantId,
            AppId = app.Id,
            InstallationId = installation.Id,
            Hash = secret.Hash,
            CodeChallenge = codeChallenge,
            RedirectUri = redirectUri,
            ExpiresAt = now + Lifetime,
        };
        return (code, secret.Value);
    }

    // One refusal for every reason: the caller learns nothing about which part was wrong.
    public void Redeem(AppRegistrationId appId, string redirectUri, string codeVerifier, DateTimeOffset now)
    {
        var matches = CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(OpaqueSecret.ChallengeOf(codeVerifier ?? string.Empty)), Encoding.ASCII.GetBytes(CodeChallenge));
        if (!matches || UsedAt is not null || now >= ExpiresAt || appId != AppId
            || !string.Equals(redirectUri, RedirectUri, StringComparison.Ordinal))
            throw new InvalidOperationException("developer_platform.grant_invalid");

        UsedAt = now;
    }
}
