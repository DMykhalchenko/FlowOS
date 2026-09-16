// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.GoogleCalendar;

// #3173 — closes the "nothing refreshes a tenant's Google Calendar token" gap: SyncSessionToCalendarHandler,
// UpdateSessionCalendarEventCommand and RemoveSessionFromCalendarCommand each decrypt ExternalAccount's
// access token and call IGoogleCalendarAdapter directly, with no expiry check and no refresh attempt —
// a token just degrades to permanently failing once Google expires it. Mirrors the ONE PROVEN pattern for
// this in the codebase, PractitionerGoogleCalendarCall.ExecuteAsync (catch unauthorized -> refresh once ->
// retry once -> let a second failure propagate), so it is adopted rather than re-invented.
public sealed class GoogleCalendarTokenRefreshCoordinator
{
    private readonly IGoogleOAuthClient _oauth;
    private readonly ICredentialEncryptionService _encryption;
    private readonly RefreshExternalTokenHandler _refreshHandler;

    public GoogleCalendarTokenRefreshCoordinator(
        IGoogleOAuthClient oauth, ICredentialEncryptionService encryption, RefreshExternalTokenHandler refreshHandler)
    {
        _oauth = oauth;
        _encryption = encryption;
        _refreshHandler = refreshHandler;
    }

    // The caller passes its own already-decrypted access token for the FIRST attempt (it already had to
    // decrypt it to build the request in the first place) and only this coordinator ever sees the
    // refresh token. `operation` is the single adapter call the caller wants retried once with a fresh
    // token — one wrapper covers InsertEventAsync/UpdateEventAsync/DeleteEventAsync/PingAsync without
    // duplicating the refresh dance at each of their four call sites.
    public async Task<T> ExecuteWithRefreshAsync<T>(
        ExternalAccount account,
        TenantId tenantId,
        string currentAccessToken,
        DateTimeOffset now,
        Func<string, Task<T>> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            return await operation(currentAccessToken).ConfigureAwait(false);
        }
        catch (GoogleCalendarApiException ex) when (ex.IsUnauthorized && account.RefreshTokenRef is not null)
        {
            var freshAccessToken = await RefreshAndPersistAsync(account, tenantId, now, cancellationToken).ConfigureAwait(false);
            // A second failure (including a second 401 — the refresh token itself may be revoked) is not
            // caught here: it propagates to the caller's own existing catch(InvalidOperationException),
            // which already marks the record Failed/Degraded exactly as it did before this coordinator
            // existed.
            return await operation(freshAccessToken).ConfigureAwait(false);
        }
    }

    // Void-returning twin of the generic overload above, for UpdateEventAsync/DeleteEventAsync (Task, not
    // Task<T>) — avoids every void call site wrapping its operation in a throwaway `return true`.
    public async Task ExecuteWithRefreshAsync(
        ExternalAccount account,
        TenantId tenantId,
        string currentAccessToken,
        DateTimeOffset now,
        Func<string, Task> operation,
        CancellationToken cancellationToken)
    {
        try
        {
            await operation(currentAccessToken).ConfigureAwait(false);
        }
        catch (GoogleCalendarApiException ex) when (ex.IsUnauthorized && account.RefreshTokenRef is not null)
        {
            var freshAccessToken = await RefreshAndPersistAsync(account, tenantId, now, cancellationToken).ConfigureAwait(false);
            await operation(freshAccessToken).ConfigureAwait(false);
        }
    }

    private async Task<string> RefreshAndPersistAsync(
        ExternalAccount account, TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (account.RefreshTokenRef is not { } encryptedRefreshToken)
            throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);

        var refreshToken = _encryption.Decrypt(encryptedRefreshToken, tenantId);
        var result = await _oauth.RefreshAsync(refreshToken, cancellationToken).ConfigureAwait(false);

        await _refreshHandler.HandleAsync(
            new RefreshExternalTokenCommand(
                tenantId, ExternalProvider.Google, ExternalCapability.CalendarSync,
                result.AccessToken, result.RefreshToken, DateTimeOffset.UtcNow.AddSeconds(result.ExpiresInSeconds), now),
            cancellationToken).ConfigureAwait(false);

        return result.AccessToken;
    }
}
