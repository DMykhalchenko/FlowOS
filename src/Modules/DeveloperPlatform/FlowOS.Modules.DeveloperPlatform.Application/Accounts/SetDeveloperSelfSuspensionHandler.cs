// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.DeveloperPlatform.Application.Accounts;

public sealed class SetDeveloperSelfSuspensionHandler(IDeveloperAccountRepository developers, TimeProvider clock)
{
    public async Task HandleAsync(PlatformActorId actorId, bool suspended, CancellationToken cancellationToken)
    {
        var account = await developers.RequireByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (suspended)
            account.SuspendSelf(clock.GetUtcNow());
        else
            account.ReinstateSelf(clock.GetUtcNow());

        await developers.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
