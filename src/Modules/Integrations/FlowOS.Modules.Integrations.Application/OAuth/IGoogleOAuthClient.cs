// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.OAuth;

// #3173 — the tenant (Pattern A) code->token exchange. AccessToken/RefreshToken are the RAW provider
// tokens; the caller encrypts them (ICredentialEncryptionService) before they ever reach ExternalAccount.
// RefreshToken is nullable — Google only returns one on the FIRST consent (access_type=offline,
// prompt=consent forces this every time so a re-connect after a revoke still gets one). ExternalAccountReference
// is populated from the exchange's id_token (openid scope) — never present on a refresh grant, since
// ExternalAccount already has one from the original connect and a refresh never changes which Google
// account a credential belongs to.
//
// Distinct from Practitioner's own IGoogleOAuthClient (same shape, same provider, different module):
// that one is Pattern B's (platform-scoped, no tenant). Cross-module reference is forbidden, so this is
// its own port rather than a shared one — see that type's own doc comment, which names this split.
public sealed record GoogleOAuthTokenResult(string AccessToken, string? RefreshToken, int ExpiresInSeconds, string? ExternalAccountReference);

// Adapter boundary rule (integration-guidelines.md): the ONLY place the Google token-endpoint URL or
// response shape is known. Distinct from IGoogleCalendarAdapter (#4410) — that one performs calendar.events
// CRUD with an already-valid access token; this one performs only the OAuth code<->token exchange.
public interface IGoogleOAuthClient
{
    Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    // The result's RefreshToken is normally NULL here: Google returns a new one only when it rotates the
    // grant, and a caller that overwrites its stored refresh token with that null has thrown away its
    // only way to refresh again — GoogleCalendarTokenRefreshCoordinator keeps the existing one unless a
    // new one actually arrives (mirrors RefreshExternalTokenCommand's own nullable NewRefreshToken).
    Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken);
}
