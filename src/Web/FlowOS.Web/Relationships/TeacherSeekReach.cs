// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;

namespace FlowOS.Web.Relationships;

// «Шукаю», kind 2 (D52-X63c/X63d, #12156 layer 4): which teachers a space's request reaches. It composes Relationships (the request), Platform (the space and its city), Practitioner (the profile and
// the collaborations), so it lives in the host. One instance per scope reads each space and each teacher once. A teacher who already leads or is paused in the space is not asked to answer it, and neither is
// the person who published the request.
internal sealed class TeacherSeekReach(
    ICityReference cities, ITenantRepository tenants, IWithheldTenants withheld, IStudioCollaborationRepository collaborations, IPractitionerHiddenActors hiddenActors)
{
    private HiddenActorSet? _hidden;
    private readonly Dictionary<TenantId, SpaceOfRequest?> _spaces = [];
    private readonly Dictionary<PlatformActorId, IReadOnlyList<StudioCollaboration>> _collaborations = [];

    // The space as a request names it: its name, the place in words, and the catalogue city (null when its address names none). Null for a space that cannot be shown.
    internal sealed record SpaceOfRequest(string Name, string? Area, string? CitySlug, string? LogoRef);

    public async Task<SpaceOfRequest?> SpaceAsync(TenantId tenantId, CancellationToken cancellationToken)
    {
        if (_spaces.TryGetValue(tenantId, out var known))
            return known;

        var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        SpaceOfRequest? space = null;
        if (tenant is { Status: TenantStatus.Active } && !await withheld.IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
        {
            string? slug = null;
            string? area = null;
            if (cities.TryResolveLocality(tenant.AddressLocality, out var city))
            {
                slug = city.Slug;
                area = city.TryGetDistrict(tenant.AddressDistrict, out var district) ? $"{district.NameUk}, {city.NameUk}" : city.NameUk;
            }

            space = new SpaceOfRequest(tenant.Name, area, slug, tenant.LogoRef);
        }

        _spaces[tenantId] = space;
        return space;
    }

    // The cities the teacher is reached in: the one their profile names, and, when it names none the catalogue knows, the cities of the spaces they lead classes in.
    public async Task<IReadOnlyCollection<string>> CitiesOfAsync(PractitionerProfile teacher, CancellationToken cancellationToken)
    {
        if (teacher.Location is { } location && cities.TryResolveLocality(location.City, out var own))
            return [own.Slug];

        var slugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var standing in await StandingsAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false))
        {
            if (standing.Status is not (CollaborationStatus.Active or CollaborationStatus.Paused))
                continue;
            if (await SpaceAsync(standing.TenantId, cancellationToken).ConfigureAwait(false) is { CitySlug: { } slug })
                slugs.Add(slug);
        }

        return slugs;
    }

    public async Task<bool> ReachesAsync(TeacherSeekRequest request, PractitionerProfile teacher, CancellationToken cancellationToken)
    {
        if (!teacher.IsLinkable || teacher.ActorId == request.PublishedBy)
            return false;

        // #9975, DEC-139 — a teacher hidden everywhere is not asked; a projection not seeded yet hides everyone.
        _hidden ??= await hiddenActors.GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        if (_hidden.Hides(teacher.ActorId))
            return false;

        if (await SpaceAsync(request.TenantId, cancellationToken).ConfigureAwait(false) is not { } space)
            return false;

        var standings = await StandingsAsync(teacher.ActorId, cancellationToken).ConfigureAwait(false);
        if (standings.Any(s => s.TenantId == request.TenantId && s.Status is CollaborationStatus.Active or CollaborationStatus.Paused))
            return false;

        return TeacherSeekMatching.Matches(
            request.Discipline, request.Format, space.CitySlug, teacher.Disciplines.Select(d => d.Name),
            await CitiesOfAsync(teacher, cancellationToken).ConfigureAwait(false));
    }

    private async Task<IReadOnlyList<StudioCollaboration>> StandingsAsync(PlatformActorId actor, CancellationToken cancellationToken)
    {
        if (!_collaborations.TryGetValue(actor, out var standings))
            _collaborations[actor] = standings = await collaborations.GetByActorAsync(actor, cancellationToken).ConfigureAwait(false);
        return standings;
    }
}
