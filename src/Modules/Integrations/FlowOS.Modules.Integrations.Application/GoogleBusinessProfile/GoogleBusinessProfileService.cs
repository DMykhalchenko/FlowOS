// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Modules.Integrations.Domain.Errors;

namespace FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;

// #10258 (G4) — reads the connected Business Profile and sets its booking link, with one silent token refresh on a 401 (the one
// proven pattern of GoogleCalendarTokenRefreshCoordinator, with this capability). A space with no connected profile is
// `integration.account_not_connected`; a second 401 propagates, so the caller reports the failure instead of retrying forever.
public sealed class GoogleBusinessProfileService
{
    private readonly IExternalAccountRepository _accounts;
    private readonly IGoogleBusinessProfileClient _client;
    private readonly IGoogleOAuthClient _oauth;
    private readonly ICredentialEncryptionService _encryption;
    private readonly RefreshExternalTokenHandler _refresh;
    private readonly TimeProvider _time;

    public GoogleBusinessProfileService(
        IExternalAccountRepository accounts,
        IGoogleBusinessProfileClient client,
        IGoogleOAuthClient oauth,
        ICredentialEncryptionService encryption,
        RefreshExternalTokenHandler refresh,
        TimeProvider time)
    {
        _accounts = accounts;
        _client = client;
        _oauth = oauth;
        _encryption = encryption;
        _refresh = refresh;
        _time = time;
    }

    public Task<GoogleBusinessLocation?> GetProfileAsync(TenantId tenantId, CancellationToken cancellationToken)
        => WithTokenAsync(tenantId, (token, _) => _client.GetFirstLocationAsync(token, cancellationToken), cancellationToken);

    // Returns false when the connected account manages no profile — there is nothing to point.
    public async Task<bool> SetBookingLinkAsync(TenantId tenantId, Uri bookingLink, CancellationToken cancellationToken)
    {
        var done = await WithTokenAsync<bool>(
            tenantId,
            async (token, _) =>
            {
                var location = await _client.GetFirstLocationAsync(token, cancellationToken).ConfigureAwait(false);
                if (location is null)
                    return false;

                await _client.SetBookingLinkAsync(token, location.Name, bookingLink, cancellationToken).ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
        return done;
    }

    private async Task<T> WithTokenAsync<T>(TenantId tenantId, Func<string, ExternalAccount, Task<T>> operation, CancellationToken cancellationToken)
    {
        var account = await _accounts.FindConnectedAsync(tenantId, ExternalProvider.Google, ExternalCapability.BusinessProfile, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(IntegrationErrors.AccountNotConnected);

        var token = _encryption.Decrypt(account.AccessTokenRef, tenantId);
        try
        {
            return await operation(token, account).ConfigureAwait(false);
        }
        catch (GoogleBusinessApiException ex) when (ex.IsUnauthorized && account.RefreshTokenRef is not null)
        {
            var fresh = await RefreshAsync(account, tenantId, cancellationToken).ConfigureAwait(false);
            return await operation(fresh, account).ConfigureAwait(false);
        }
    }

    private async Task<string> RefreshAsync(ExternalAccount account, TenantId tenantId, CancellationToken cancellationToken)
    {
        var refreshToken = _encryption.Decrypt(account.RefreshTokenRef!, tenantId);
        var result = await _oauth.RefreshAsync(refreshToken, cancellationToken).ConfigureAwait(false);
        var now = _time.GetUtcNow();

        await _refresh.HandleAsync(
            new RefreshExternalTokenCommand(
                tenantId, ExternalProvider.Google, ExternalCapability.BusinessProfile,
                result.AccessToken, result.RefreshToken, now.AddSeconds(result.ExpiresInSeconds), now),
            cancellationToken).ConfigureAwait(false);

        return result.AccessToken;
    }
}
