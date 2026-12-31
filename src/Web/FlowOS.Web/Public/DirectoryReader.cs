// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Geo;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Public;

// The catalogue for a visitor of the site and for a request of the app alike.
public sealed class DirectoryReader(
    IDiscoverClient discover, IPublicStudioDirectoryClient studios, IPersonAvatarClient faces, IPublicScheduleClient schedule, IClassCatalogueLinks classes,
    ICatalogueReader catalogue, IViewerProfileCityClient cities, VisitorCityHint cityHint, IReleaseFlagGate released, StudioTime time, ILogger<DirectoryReader> logger) : IDirectoryReader
{
    public async Task<DirectoryOptions> ReadOptionsAsync(PlatformActorId? person, CancellationToken cancellationToken) => new(
        await classes.CatalogueExistsAsync(cancellationToken),
        released.IsEnabled(ReleaseFlags.RelationshipsSeek),
        await studios.GetListableLocalitiesAsync(cancellationToken),
        await ReadCityAsync(person, cancellationToken),
        cityHint.Value,
        AmenityGroups(),
        Directions());

    public async Task<DirectoryTeachers> ReadTeachersAsync(DirectoryTeachersRequest request, CancellationToken cancellationToken)
    {
        // One row beyond the window answers "is there more?" without a total-count read (spec.md → Paging).
        var rows = await discover.SearchPractitionersAsync(
            null, request.Disciplines is { Count: > 0 } asked ? asked : null, request.Locality, request.Name, request.Take + 1, cancellationToken);
        if (rows.Count == 0)
            return DirectoryTeachers.None;

        var hasMore = rows.Count > request.Take;
        var window = hasMore ? [.. rows.Take(request.Take)] : rows;
        return new DirectoryTeachers(window, await faces.GetManyAsync([.. window.Select(r => new PlatformActorId(r.ActorId))], cancellationToken), hasMore);
    }

    public async Task<DirectorySpaces> ReadSpacesAsync(DirectorySpacesRequest request, CancellationToken cancellationToken)
    {
        var (items, hasMore) = await studios.GetListableStudiosAsync(
            request.Take, cancellationToken, request.Locality, request.Amenities, request.Disciplines is { Count: > 0 } asked ? asked : null);
        return new DirectorySpaces(items, hasMore);
    }

    public async Task<DirectoryTotals> ReadTotalsAsync(string? locality, CancellationToken cancellationToken) => new(
        await discover.CountPractitionersAsync(locality, cancellationToken), await studios.CountListableStudiosAsync(locality, cancellationToken));

    public Task<CatalogSchedule> ReadScheduleAsync(DirectoryScheduleRequest request, CancellationToken cancellationToken) =>
        schedule.GetCatalogScheduleAsync(new CatalogScheduleRequest(request.Teachers, request.Spaces, time.UtcNow), cancellationToken);

    // Only an order: a profile that cannot be read leaves the cities as they were.
    private async Task<string?> ReadCityAsync(PlatformActorId? person, CancellationToken cancellationToken)
    {
        try
        {
            return person is { } id ? await cities.GetCityAsync(id, cancellationToken) : await cities.GetOwnCityAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Profile city for the catalogue's city order could not be read");
            return null;
        }
    }

    private List<DirectoryAmenityGroup> AmenityGroups()
    {
        var entries = catalogue.GetAll(CatalogueKind.Amenity).ToLookup(e => e.Group ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        return [.. catalogue.GetGroups(CatalogueKind.Amenity)
            .Select(g => new DirectoryAmenityGroup(g.Key, g.NameUk, g.NameEn, [.. entries[g.Key]]))
            .Where(g => g.Entries.Count > 0)];
    }

    private List<DirectoryDirection> Directions()
    {
        var entries = catalogue.GetAll(CatalogueKind.Discipline).ToLookup(e => e.Group ?? string.Empty, StringComparer.OrdinalIgnoreCase);
        return [.. catalogue.GetGroups(CatalogueKind.Discipline).Select(g => new DirectoryDirection(g.Key, g.NameUk, g.NameEn, [.. entries[g.Key].Select(e => e.Key)]))];
    }
}
