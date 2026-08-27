// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Ports;

// TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4416) — Pattern B's code->token exchange
// (google-calendar-blueprint.md). AccessToken/RefreshToken are the RAW provider tokens; the caller
// encrypts them (ICredentialEncryptionService) before they ever reach the aggregate. RefreshToken is
// nullable — Google only returns one on the FIRST consent (access_type=offline, prompt=consent forces
// this every time so a re-connect after a revoke still gets one), so a caller must treat a null refresh
// token on a genuine first-connect as an exchange defect, not silently proceed with an access-only
// credential that cannot be refreshed later.
public sealed record GoogleOAuthTokenResult(string AccessToken, string? RefreshToken, int ExpiresInSeconds);

// Adapter boundary rule (integration-guidelines.md): the ONLY place the Google token-endpoint URL or
// response shape is known. Distinct from Integrations module's own Google Calendar EVENTS adapter
// (#4410, IGoogleCalendarAdapter) — this one performs only the OAuth code->token exchange, never touches
// calendar.events data, and belongs to Practitioner (Pattern B is platform-scoped) rather than
// Integrations (which owns Pattern A, the tenant-scoped studio calendar).
public interface IGoogleOAuthClient
{
    Task<GoogleOAuthTokenResult> ExchangeCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    // #4562 — the refresh grant. Without it a stored access token simply expires (Google's are ~1 hour)
    // and every connection degrades within the hour of being made, so "reconnect" became the normal
    // practitioner experience rather than an exceptional one.
    //
    // The result's RefreshToken is normally NULL here: Google returns a new one only when it rotates the
    // grant, and a caller that overwrites its stored refresh token with that null has thrown away its
    // only way to refresh again. Keep the existing one unless a new one actually arrives.
    Task<GoogleOAuthTokenResult> RefreshAsync(string refreshToken, CancellationToken cancellationToken);

    // TRC-PRACTITIONER-CALENDAR-001/TRC-GOOGLE-CALENDAR-001 (#4417) — Google's revoke endpoint accepts
    // either an access or a refresh token and invalidates the whole grant either way. Best-effort from
    // the caller's point of view: the caller must clear its own local credential regardless of whether
    // this call succeeds, since a token Google already considers invalid (expired, already revoked from
    // Google's own account settings) still needs FlowOS's own copy gone.
    Task RevokeAsync(string token, CancellationToken cancellationToken);
}
