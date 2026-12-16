// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public sealed class DeprecateAppVersionHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps, TimeProvider clock)
{
    public async Task HandleAsync(PlatformActorId actorId, AppRegistrationId appId, int number, CancellationToken cancellationToken)
    {
        var (_, app) = await OwnedApps.RequireAsync(developers, apps, actorId, appId, cancellationToken).ConfigureAwait(false);
        app.Deprecate(number, clock.GetUtcNow());
        await apps.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
