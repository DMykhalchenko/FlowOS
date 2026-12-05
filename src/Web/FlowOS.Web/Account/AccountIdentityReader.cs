// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Account;

// #12190 — reads through its own child scope (ADR-0014): a door on the circuit that resolved a UserManager there would share the circuit's
// Identity DbContext with every component on screen. The name follows LinkedClientIdentityResolver (Student profile, then Practitioner).
public sealed class AccountIdentityReader : IAccountIdentityReader
{
    private readonly IServiceScopeFactory _scopeFactory;

    public AccountIdentityReader(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<AccountIdentity?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var user = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actorId.Value.ToString()).ConfigureAwait(false);
        if (user is null) return null;

        var (displayName, _) = await LinkedClientIdentityResolver.ResolveAsync(
            sp.GetRequiredService<IStudentClient>(), sp.GetRequiredService<IPractitionerClient>(), user, actorId, cancellationToken).ConfigureAwait(false);

        return AccountIdentity.Of(user, displayName);
    }
}
