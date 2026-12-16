// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public static class OwnedApps
{
    // Visibility and deprecation take no developer in the domain, so ownership is checked here for every command.
    public static async Task<(DeveloperAccount Developer, AppRegistration App)> RequireAsync(
        IDeveloperAccountRepository developers,
        IAppRegistrationRepository apps,
        PlatformActorId actorId,
        AppRegistrationId appId,
        CancellationToken cancellationToken)
    {
        var developer = await developers.RequireByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        var app = await apps.FindAsync(appId, cancellationToken).ConfigureAwait(false);
        if (app is null || app.DeveloperId != developer.Id)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        if (developer.IsSuspended)
            throw new InvalidOperationException("developer_platform.account_suspended");

        return (developer, app);
    }
}
