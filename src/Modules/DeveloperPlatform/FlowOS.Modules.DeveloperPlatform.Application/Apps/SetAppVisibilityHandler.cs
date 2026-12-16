// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public sealed class SetAppVisibilityHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps, TimeProvider clock)
{
    public async Task HandleAsync(PlatformActorId actorId, AppRegistrationId appId, AppVisibility visibility, CancellationToken cancellationToken)
    {
        var (_, app) = await OwnedApps.RequireAsync(developers, apps, actorId, appId, cancellationToken).ConfigureAwait(false);
        app.SetVisibility(visibility, clock.GetUtcNow());
        await apps.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
