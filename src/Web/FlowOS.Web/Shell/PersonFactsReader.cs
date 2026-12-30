// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using FlowOS.Web.Components;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Shell;

// #13842 — the person's card for a caller with no page around it (the app). «Teaches» asks what the web's menu asks, over the claims a sign-in would give, so the two cannot disagree.
internal sealed class PersonFactsReader(
    IPractitionerClient practitioners,
    IStudentClient students,
    IAccountIdentityReader identities,
    IPersonAvatarClient avatars,
    IServiceScopeFactory scopes) : IPersonFactsReader
{
    public async Task<PersonFacts> ReadAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var practitioner = await practitioners.GetOwnProfileAsync(actor, cancellationToken);
        var name = (practitioner?.DisplayName ?? (practitioner is null ? (await students.GetOwnProfileAsync(actor, cancellationToken))?.DisplayName : null))?.Trim() ?? string.Empty;
        var email = (await identities.ReadAsync(actor, cancellationToken))?.ConfirmedEmail;
        var photo = await avatars.GetAsync(actor, cancellationToken);
        var teaches = await TeachesAsync(actor);

        return new PersonFacts(
            name,
            AccountSurface.InitialOf(name, email),
            photo is null ? null : $"/media/{photo}",
            teaches,
            string.IsNullOrWhiteSpace(practitioner?.Location) ? null : practitioner.Location,
            AccountSurface.PublicProfileHrefOf(practitioner),
            email,
            teaches && practitioner?.Slug is not null ? FacetRoutes.Profile(AppFacet.Teacher) : null);
    }

    private async Task<bool> TeachesAsync(PlatformActorId actor)
    {
        await using var scope = scopes.CreateAsyncScope();
        var user = await scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(actor.Value.ToString());
        if (user is null)
            return false;

        var principal = await scope.ServiceProvider.GetRequiredService<IUserClaimsPrincipalFactory<FlowOSUser>>().CreateAsync(user);
        return await scope.ServiceProvider.GetRequiredService<ActiveFacetRoles>().HoldsAsync(principal, AppFacet.Teacher);
    }
}
