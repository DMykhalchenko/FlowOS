// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Components;

public interface IActiveFacetClient
{
    // The facet this person last chose, or null when they have never chosen — or when the role behind
    // the stored choice is no longer theirs.
    Task<AppFacet?> GetAsync(Guid userId, CancellationToken cancellationToken);

    Task SetAsync(Guid userId, AppFacet facet, CancellationToken cancellationToken);
}

// Remembers the chosen facet ON THE PERSON, so it survives what a circuit cannot (#2583).
//
// ActiveFacetState is Scoped, and in Blazor Server one scope is one circuit: every full page load — F5,
// a direct link, a reconnect, tomorrow morning — built a fresh one and made the user a Student again.
// The rule this restores is not new; it is the owner ruling of 2026-07-08 already quoted in MainLayout,
// "the selected role persists until the next EXPLICIT switch". It was simply never true across a reload.
//
// Each operation resolves UserManager from a fresh DI child scope rather than constructor-injecting it,
// so a call from the shell and one from a page can never race on the single circuit-scoped DbContext
// behind it (#2453, ADR-0014).
public sealed class ActiveFacetClient : IActiveFacetClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ActiveFacetClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<AppFacet?> GetAsync(Guid userId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user?.ActiveFacetRole is not { } role)
            return null;

        // A STORED FACET IS A LENS, NEVER AN AUTHORISATION. The role may have been revoked since the
        // person chose it — a teacher who is no longer a teacher must not be handed the teacher shell
        // because a row in the database still remembers last Tuesday. Ask who they are NOW.
        if (!await users.IsInRoleAsync(user, role).ConfigureAwait(false))
            return null;

        return FromRole(role);
    }

    public async Task SetAsync(Guid userId, AppFacet facet, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        var user = await users.FindByIdAsync(userId.ToString()).ConfigureAwait(false);
        if (user is null)
            return;

        user.SetActiveFacet(ToRole(facet));
        await users.UpdateAsync(user).ConfigureAwait(false);
    }

    private static string ToRole(AppFacet facet) => facet switch
    {
        AppFacet.Teacher => FlowOSRoles.Teacher,
        AppFacet.Host => FlowOSRoles.Host,
        _ => FlowOSRoles.Student,
    };

    private static AppFacet? FromRole(string role) => role switch
    {
        FlowOSRoles.Teacher => AppFacet.Teacher,
        FlowOSRoles.Host => AppFacet.Host,
        FlowOSRoles.Student => AppFacet.Student,
        _ => null,
    };
}
