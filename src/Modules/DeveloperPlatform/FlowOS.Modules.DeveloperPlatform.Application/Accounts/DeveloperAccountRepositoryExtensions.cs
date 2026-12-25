// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;

namespace FlowOS.Modules.DeveloperPlatform.Application.Accounts;

public static class DeveloperAccountRepositoryExtensions
{
    // The person acts only as their own developer account; no account id arrives from outside.
    public static async Task<DeveloperAccount> RequireByActorAsync(
        this IDeveloperAccountRepository developers, PlatformActorId actorId, CancellationToken cancellationToken) =>
        await developers.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("developer_platform.account_not_found");

    public static async Task<DeveloperAccount> RequireAsync(
        this IDeveloperAccountRepository developers, DeveloperAccountId id, CancellationToken cancellationToken) =>
        await developers.FindAsync(id, cancellationToken).ConfigureAwait(false)
        ?? throw new InvalidOperationException("developer_platform.account_not_found");
}
