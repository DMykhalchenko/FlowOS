// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Account;
using FlowOS.Web.Components;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;

namespace FlowOS.Web.Shell;

// #13842 — the person's card for a caller with no page around it (the app). «Teaches» asks what the web's menu asks, over the claims a sign-in would give, so the two cannot disagree.
internal sealed class PersonFactsReader(
    IPractitionerClient practitioners,
    IStudentClient students,
    IAccountIdentityReader identities,
    IPersonAvatarClient avatars,
    IPersonPrincipalReader principals,
    IReleaseFlagGate flags,
    IServiceScopeFactory scopes) : IPersonFactsReader
{
    public async Task<PersonFacts> ReadAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        var practitioner = await practitioners.GetOwnProfileAsync(actor, cancellationToken);
        var name = (practitioner?.DisplayName ?? (practitioner is null ? (await students.GetOwnProfileAsync(actor, cancellationToken))?.DisplayName : null))?.Trim() ?? string.Empty;
        var email = (await identities.ReadAsync(actor, cancellationToken))?.ConfirmedEmail;
        var photo = await avatars.GetAsync(actor, cancellationToken);
        var (teaches, creates) = await RolesAsync(actor);

        return new PersonFacts(
            name,
            AccountSurface.InitialOf(name, email),
            photo is null ? null : $"/media/{photo}",
            teaches,
            string.IsNullOrWhiteSpace(practitioner?.Location) ? null : practitioner.Location,
            AccountSurface.PublicProfileHrefOf(practitioner),
            email,
            teaches && practitioner?.Slug is not null ? FacetRoutes.Profile(AppFacet.Teacher) : null,
            creates,
            !creates && flags.IsEnabled(ReleaseFlags.RelationshipsSeek));
    }

    private async Task<(bool Teaches, bool Creates)> RolesAsync(PlatformActorId actor)
    {
        if (await principals.ReadAsync(actor) is not { } principal)
            return (false, false);

        await using var scope = scopes.CreateAsyncScope();
        var facets = scope.ServiceProvider.GetRequiredService<ActiveFacetRoles>();
        var shown = await facets.DefaultViewRolesAsync(principal);
        return (await facets.HoldsAsync(principal, AppFacet.Teacher), shown.Contains(FlowOSRoles.Teacher) || shown.Contains(FlowOSRoles.Host));
    }
}
