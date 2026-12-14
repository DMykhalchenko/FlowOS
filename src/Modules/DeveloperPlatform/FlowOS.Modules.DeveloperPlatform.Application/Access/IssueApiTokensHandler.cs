// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Application.Access;

// ADR-0028 §2–§4: the two grants of the token endpoint. There is no grant without a studio's installation.
public sealed class IssueApiTokensHandler(
    IAppRegistrationRepository apps, ITenantAppInstallationRepository installations, IApiAccessStore access, TimeProvider clock)
{
    public async Task<ApiTokenOutcome> ExchangeCodeAsync(
        Guid clientId, string clientSecret, string code, string redirectUri, string codeVerifier, CancellationToken cancellationToken)
    {
        var app = await AuthenticateAsync(clientId, clientSecret, cancellationToken).ConfigureAwait(false);
        if (app is null)
            return ApiTokenOutcome.InvalidClient;
        var found = await access.FindCodeAsync(OpaqueSecret.HashOf(code), cancellationToken).ConfigureAwait(false);
        var installation = await LiveAsync(found?.InstallationId, cancellationToken).ConfigureAwait(false);
        if (found is null || installation is null)
            return ApiTokenOutcome.InvalidGrant;

        var now = clock.GetUtcNow();
        try
        {
            found.Redeem(app.Id, redirectUri, codeVerifier, now);
        }
        catch (InvalidOperationException)
        {
            return ApiTokenOutcome.InvalidGrant;
        }

        return await IssueAsync(installation, Guid.NewGuid(), now, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ApiTokenOutcome> RefreshAsync(
        Guid clientId, string clientSecret, string refreshToken, CancellationToken cancellationToken)
    {
        var app = await AuthenticateAsync(clientId, clientSecret, cancellationToken).ConfigureAwait(false);
        if (app is null)
            return ApiTokenOutcome.InvalidClient;
        var found = await access.FindTokenAsync(OpaqueSecret.HashOf(refreshToken), cancellationToken).ConfigureAwait(false);
        var installation = await LiveAsync(found?.InstallationId, cancellationToken).ConfigureAwait(false);
        if (found is null || installation is null)
            return ApiTokenOutcome.InvalidGrant;

        var now = clock.GetUtcNow();
        bool first;
        try
        {
            first = found.TryRotate(app.Id, now);
        }
        catch (InvalidOperationException)
        {
            return ApiTokenOutcome.InvalidGrant;
        }

        if (!first)
        {
            // A used refresh token means a copy exists somewhere: everything from that consent goes, and the event records it.
            // A refresh running at the same moment may change a row first; the family must still go.
            for (var attempt = 0; attempt < 3; attempt++)
            {
                await access.RemoveFamilyAsync(found.FamilyId, cancellationToken).ConfigureAwait(false);
                if (await access.TrySaveAsync(cancellationToken).ConfigureAwait(false))
                    break;
            }

            return ApiTokenOutcome.InvalidGrant;
        }

        return await IssueAsync(installation, found.FamilyId, now, cancellationToken).ConfigureAwait(false);
    }

    private async Task<AppRegistration?> AuthenticateAsync(Guid clientId, string clientSecret, CancellationToken cancellationToken)
    {
        var app = await apps.FindAsync(new AppRegistrationId(clientId), cancellationToken).ConfigureAwait(false);
        return app is not null && app.AcceptsSecret(clientSecret) ? app : null;
    }

    private async Task<TenantAppInstallation?> LiveAsync(AppInstallationId? id, CancellationToken cancellationToken)
    {
        if (id is null)
            return null;
        var installation = await installations.FindAsync(id.Value, cancellationToken).ConfigureAwait(false);
        return installation is { IsLive: true } ? installation : null;
    }

    private async Task<ApiTokenOutcome> IssueAsync(
        TenantAppInstallation installation, Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await access.RemoveExpiredAsync(installation.Id, now, cancellationToken).ConfigureAwait(false);
        var (accessToken, accessValue) = ApiToken.Issue(installation, ApiTokenKind.Access, familyId, now);
        var (refreshToken, refreshValue) = ApiToken.Issue(installation, ApiTokenKind.Refresh, familyId, now);
        access.Add(accessToken);
        access.Add(refreshToken);

        return await access.TrySaveAsync(cancellationToken).ConfigureAwait(false)
            ? ApiTokenOutcome.Issued(new ApiTokenPair(accessValue, refreshValue, installation.Scopes.ToList()))
            : ApiTokenOutcome.InvalidGrant;
    }
}
