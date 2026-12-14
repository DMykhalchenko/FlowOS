// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Account;

// #12862 — answers CRM's «does this actor still have an account»: an actor is the account's own id. A row that is not there, and one the person deleted
// (a stand reset leaves the old generation as a deleted row until the weekly purge, which has not been running), both read as gone — otherwise the same
// e-mail booking again under its new account is refused for as long as the row lingers. Resolved per call from a fresh child scope (ADR-0014): the handler that asks may run on a circuit-wide scope.
public sealed class PlatformActorDirectory : IPlatformActorDirectory
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformActorDirectory(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<bool> ExistsAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actor.Value.ToString()).ConfigureAwait(false);
        return user is { IsDeleted: false };
    }
}
