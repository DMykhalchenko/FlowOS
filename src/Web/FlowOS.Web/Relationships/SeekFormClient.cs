// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

internal sealed class SeekFormClient : ISeekFormClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly ICityReference _cities;

    public SeekFormClient(IServiceScopeFactory scopeFactory, IDisciplineTaxonomyReader taxonomy, ICityReference cities)
    {
        _scopeFactory = scopeFactory;
        _taxonomy = taxonomy;
        _cities = cities;
    }

    public async Task<SeekFormTarget?> FindSpaceAsync(string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var tenant = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(slug, cancellationToken).ConfigureAwait(false);
        // Review of #12161: only an Active space that is not a withheld review account (DEC-401) has a form, as with its other deeper addresses
        // (PublicSurfaceExistenceMiddleware). The guest door re-reads through here, so it refuses the same spaces.
        if (tenant is not { Status: TenantStatus.Active }
            || await scope.ServiceProvider.GetRequiredService<IWithheldTenants>().IsWithheldAsync(tenant.Id, cancellationToken).ConfigureAwait(false))
            return null;

        var taught = await scope.ServiceProvider.GetRequiredService<ITenantTaughtDisciplinesReader>().GetAsync(tenant.Id, cancellationToken).ConfigureAwait(false);

        // The place is the space's own city and district, but only while both are on the catalogue's list: a request must never carry a
        // slug SeekSessionHandler would refuse (an address in a city with no catalogue entry gives no place at all).
        SeekPlace? place = null;
        string? area = null;
        if (_cities.TryResolveLocality(tenant.AddressLocality, out var city))
        {
            var hasDistrict = city.TryGetDistrict(tenant.AddressDistrict, out var district);
            place = new SeekPlace(city.Slug, hasDistrict ? district.Slug : null);
            area = hasDistrict ? $"{district.NameUk}, {city.NameUk}" : city.NameUk;
        }

        return new SeekFormTarget(
            SeekTargetKind.Space, tenant.Slug, tenant.Name, area, tenant.LogoRef, tenant.Id, Teacher: null, place, Chips(taught));
    }

    public async Task<SeekFormTarget?> FindTeacherAsync(string slug, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<GetPublicProfileBySlugHandler>()
            .HandleAsync(new GetPublicProfileBySlugQuery(slug), cancellationToken).ConfigureAwait(false);
        if (profile is null)
            return null;

        return new SeekFormTarget(
            SeekTargetKind.Teacher, profile.Slug, profile.DisplayName, AreaLine: null, LogoRef: null, Space: null,
            new PlatformActorId(profile.ActorId), Place: null, Chips(profile.Disciplines.Select(d => d.Name)));
    }

    // D52-X63p: the five chips of board SeekFormGeneral; any other discipline is picked from the catalogue by the page.
    private static readonly string[] GeneralChips = ["Hatha", "Vinyasa", "Pilates", "Yin", "Stretch"];

    public SeekFormTarget General() => new(
        SeekTargetKind.General, Slug: string.Empty, Name: string.Empty, AreaLine: null, LogoRef: null, Space: null, Teacher: null, Place: null,
        Chips(GeneralChips));

    public async Task<Guid> SendAsync(PlatformActorId student, SeekFormTarget target, SeekFormState state, CancellationToken cancellationToken)
    {
        if (!state.IsCompleteFor(target.Kind) || state.Format is not { } format)
            throw new InvalidOperationException("relationships.seek_when_required");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var id = await scope.ServiceProvider.GetRequiredService<SeekSessionHandler>().HandleAsync(
            new SeekSessionCommand(
                student,
                target.Teacher,
                state.When,
                format,
                Note: null,
                target.Space,
                state.Discipline,
                // Online is a format, not a place (board SeekFormGeneral): an online request names no city.
                format == SessionFormat.Online ? null
                    : target.Kind != SeekTargetKind.General ? target.Place
                    : state.City is { } city ? new SeekPlace(city, state.District) : null,
                state.Level),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }

    public async Task<SeekFormSent?> GetSentAsync(PlatformActorId student, Guid requestId, SeekFormTarget target, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var request = await scope.ServiceProvider.GetRequiredService<ISessionInterestRequestRepository>()
            .FindAsync(new SessionInterestRequestId(requestId), cancellationToken).ConfigureAwait(false);
        if (request is null || request.StudentId != student || !SentThrough(request, target))
            return null;

        return new SeekFormSent(
            new SeekFormState(
                request.Discipline, request.Format, request.WhenDays, request.WhenParts, request.Level, request.PlaceCitySlug, request.PlaceDistrictSlug),
            request.ExpiresAtUtc);
    }

    // «Запит надіслано» states the request back only under the link it was sent through: under another one the page would name
    // an addressee («Кому») or a place («Де») the request never had (review of #12163).
    private static bool SentThrough(SessionInterestRequest request, SeekFormTarget target) => target.Kind switch
    {
        SeekTargetKind.Teacher => request.PractitionerId == target.Teacher,
        SeekTargetKind.General => request.PractitionerId is null && request.StudioHintId is null,
        _ => request.PractitionerId is null && target.Space is { } space && request.StudioHintId == space.Value,
    };

    // In the catalogue's order of the names given, each once; a name the catalogue no longer has is not offered (the handler would refuse it).
    private IReadOnlyList<SeekDisciplineChip> Chips(IEnumerable<string> names)
    {
        var catalogue = _taxonomy.GetAll();
        var uk = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk";
        return [.. names
            .Select(n => catalogue.FirstOrDefault(c => string.Equals(c.Name, n, StringComparison.OrdinalIgnoreCase)))
            .OfType<DisciplineTaxonomyEntry>()
            .Where(c => !c.Confidential)
            .DistinctBy(c => c.Name)
            .Select(c => new SeekDisciplineChip(c.Name, uk && !string.IsNullOrWhiteSpace(c.NameUk) ? c.NameUk : c.Name))];
    }
}
