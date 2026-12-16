// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Apps;

public sealed class RegisterAppHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps, TimeProvider clock)
{
    public async Task<AppRegistrationId> HandleAsync(PlatformActorId actorId, string name, CancellationToken cancellationToken)
    {
        var developer = await developers.RequireByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        var app = AppRegistration.Register(developer, name, clock.GetUtcNow());
        apps.Add(app);
        await apps.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return app.Id;
    }
}
