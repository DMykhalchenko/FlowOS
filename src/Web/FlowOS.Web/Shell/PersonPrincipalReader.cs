// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Shell;

/// <summary>The claims a sign-in would give this person, for a caller with no page around it (the app): what asks about a role asks the same thing the web asks.</summary>
public interface IPersonPrincipalReader
{
    /// <summary>Null when there is no such account.</summary>
    Task<ClaimsPrincipal?> ReadAsync(PlatformActorId actor);
}

internal sealed class PersonPrincipalReader(IServiceScopeFactory scopes) : IPersonPrincipalReader
{
    public async Task<ClaimsPrincipal?> ReadAsync(PlatformActorId actor)
    {
        await using var scope = scopes.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actor.Value.ToString());
        return user is null ? null : await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<FlowOSUser>>().CreateAsync(user);
    }
}
