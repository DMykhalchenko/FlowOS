// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text.Json;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Security;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.Extensions.Logging;

namespace FlowOS.Modules.Practitioner.Application.Integrations;

public enum GoogleAccessTokenOutcome
{
    Available = 0,

    // The stored blob could not be decrypted or parsed, or holds no access token. Nothing to retry —
    // only a reconnect produces a readable credential.
    Unreadable = 1,

    // The token had expired and Google refused the refresh grant (revoked from the Google account,
    // consent withdrawn, client secret rotated). The practitioner must reconnect; the caller records
    // Degraded so Settings says so instead of claiming the connection is fine.
    RefreshFailed = 2,
}

public sealed record GoogleAccessTokenResult(GoogleAccessTokenOutcome Outcome, string? AccessToken)
{
    public static readonly GoogleAccessTokenResult Unreadable = new(GoogleAccessTokenOutcome.Unreadable, null);
    public static readonly GoogleAccessTokenResult RefreshFailed = new(GoogleAccessTokenOutcome.RefreshFailed, null);

    public static GoogleAccessTokenResult Available(string accessToken) => new(GoogleAccessTokenOutcome.Available, accessToken);
}

// #4562 — the single place a caller turns a stored credential into a token that is actually usable.
//
// Before this, three read paths (pull-sync's Prepare, push-sync's Prepare, the delete path) each
// deserialized the blob into a minimal `(string? AccessToken)` shape and handed that token straight to
// the adapter. The callback wrote RefreshToken and ExpiresAtUtc from the first exchange; nothing ever
// read either field again, and no code anywhere exchanged a refresh token for a new access token. A
// Google access token lasts about an hour, so every connection was expected to fail within an hour of
// being made, whether or not the credential was still valid — #4525's Degraded wiring then reported that
// honestly, which made "reconnect" the routine practitioner experience rather than an exceptional one.
//
// The aggregate already anticipated this: MarkDegraded REFUSES IntegrationFailureReason.TokenExpired
// with practitioner_integration.token_refresh_required_before_degraded, and RefreshFailed has existed as
// a reason with no caller. The domain said "refresh first" before a refresh existed to do.
public sealed class PractitionerGoogleAccessTokens
{
    // Refresh a little before the token actually dies: the returned token is handed to an adapter call
    // that then has to travel, and a token with four seconds left is a 401 in a slower moment.
    public static readonly TimeSpan ExpiryLeeway = TimeSpan.FromMinutes(5);

    private readonly ICredentialEncryptionService _encryption;
    private readonly IGoogleOAuthClient _oauth;
    private readonly IPractitionerIntegrationRepository _integrations;
    private readonly ILogger<PractitionerGoogleAccessTokens> _logger;

    public PractitionerGoogleAccessTokens(
        ICredentialEncryptionService encryption,
        IGoogleOAuthClient oauth,
        IPractitionerIntegrationRepository integrations,
        ILogger<PractitionerGoogleAccessTokens> logger)
    {
        _encryption = encryption;
        _oauth = oauth;
        _integrations = integrations;
        _logger = logger;
    }

    public async Task<GoogleAccessTokenResult> ResolveAsync(
        PractitionerIntegration integration, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (ReadCredential(integration) is not { } payload)
            return GoogleAccessTokenResult.Unreadable;

        // A null ExpiresAtUtc means the exchange returned no expires_in, so the token's lifetime is
        // UNKNOWN — and an unknown spent as "expired" would refresh on every single tick, burning the
        // grant's quota for a token that may be perfectly good. Hand the stored one over; if it is in
        // fact dead the adapter's own failure degrades the integration, which is #4525's path — or, since
        // #4570, is answered by RefreshAsync below before it gets that far.
        if (payload.ExpiresAtUtc is not { } expiresAt || expiresAt - ExpiryLeeway > now)
            return GoogleAccessTokenResult.Available(payload.AccessToken);

        return await RefreshCoreAsync(integration, payload, now, cancellationToken).ConfigureAwait(false);
    }

    // #4570 — refresh REGARDLESS of what the stored expiry says, for the caller that has just been told
    // 401 by Google on a token whose ExpiresAtUtc still looks fine. That disagreement is the whole point:
    // clock skew, a grant the account revoked early, a client secret rotated server-side. ResolveAsync
    // cannot cover it, because its question is "does the stored expiry say this is dead" and the stored
    // expiry is exactly the thing that is wrong here.
    public async Task<GoogleAccessTokenResult> RefreshAsync(
        PractitionerIntegration integration, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (ReadCredential(integration) is not { } payload)
            return GoogleAccessTokenResult.Unreadable;

        return await RefreshCoreAsync(integration, payload, now, cancellationToken).ConfigureAwait(false);
    }

    private PractitionerGoogleCredentialPayload? ReadCredential(PractitionerIntegration integration)
    {
        if (integration.Credential is not { } credential)
            return null;

        PractitionerGoogleCredentialPayload? payload;
        try
        {
            var plaintext = _encryption.Decrypt(credential.EncryptedValue, integration.ActorId);
            payload = JsonSerializer.Deserialize<PractitionerGoogleCredentialPayload>(plaintext);
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException)
        {
            _logger.LogWarning(
                ex, "Stored credential for integration {IntegrationId} could not be read.", integration.Id.Value);
            return null;
        }

        return payload is null || string.IsNullOrWhiteSpace(payload.AccessToken) ? null : payload;
    }

    private async Task<GoogleAccessTokenResult> RefreshCoreAsync(
        PractitionerIntegration integration, PractitionerGoogleCredentialPayload payload, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(payload.RefreshToken))
        {
            // Google issues a refresh token only on the first consent. A credential without one cannot
            // be kept alive at all, so this is a reconnect, not a retry — same outcome as a refused
            // refresh, and named as one rather than logged as a curiosity.
            _logger.LogWarning(
                "Integration {IntegrationId} has an expired access token and no refresh token — reconnect required.",
                integration.Id.Value);
            return GoogleAccessTokenResult.RefreshFailed;
        }

        GoogleOAuthTokenResult refreshed;
        try
        {
            refreshed = await _oauth.RefreshAsync(payload.RefreshToken, cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Refreshing the Google access token for integration {IntegrationId} failed.", integration.Id.Value);
            return GoogleAccessTokenResult.RefreshFailed;
        }

        // KEEP the existing refresh token unless Google actually sent a new one. A refresh grant normally
        // answers without one, so `refreshed.RefreshToken` is null on the happy path — writing that null
        // back would discard the only thing that can refresh again, and the connection would die exactly
        // one hour later with no way to tell that from never having refreshed at all.
        var next = new PractitionerGoogleCredentialPayload(
            refreshed.AccessToken,
            string.IsNullOrWhiteSpace(refreshed.RefreshToken) ? payload.RefreshToken : refreshed.RefreshToken,
            refreshed.ExpiresInSeconds > 0 ? now.AddSeconds(refreshed.ExpiresInSeconds) : null);

        // Same purpose (the ActorId) the blob was encrypted under — a DataProtection purpose is a KEY,
        // not a label, so re-encrypting under any other one makes this credential permanently unreadable.
        var encrypted = _encryption.Encrypt(JsonSerializer.Serialize(next), integration.ActorId);
        integration.RotateCredential(OAuthCredential.From(encrypted));
        await _integrations.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return GoogleAccessTokenResult.Available(refreshed.AccessToken);
    }
}
