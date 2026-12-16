// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Application.Accounts;

public sealed class RegisterDeveloperHandler(IDeveloperAccountRepository developers, TimeProvider clock)
{
    // One account per person: a repeated registration answers with the account there is.
    public async Task<DeveloperAccountId> HandleAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
    {
        var existing = await developers.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            return existing.Id;

        var account = DeveloperAccount.Register(actorId, displayName, clock.GetUtcNow());
        developers.Add(account);
        await developers.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return account.Id;
    }
}
