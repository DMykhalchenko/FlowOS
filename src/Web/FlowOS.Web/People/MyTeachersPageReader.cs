// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Geo;
using FlowOS.Web.Platform;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;

namespace FlowOS.Web.People;

// «Викладачі» for a circuit and for a request of the app alike: the person is the one it is asked about, never the one a circuit is signed in as.
public sealed class MyTeachersPageReader(
    IMyTeachersClient teachers, IFollowedPractitionersClient followed, IFollowClient follows, IPersonAvatarClient faces, IDiscoverClient discover, IPublicStudioDirectoryClient studios,
    IPublicScheduleClient schedule, IViewerProfileCityClient cities, TimeProvider clock, ILogger<MyTeachersPageReader> logger) : IMyTeachersPageReader
{
    // How many teachers and how many spaces «Поруч» holds.
    private const int NearbyLimit = 60;

    private static readonly IReadOnlyDictionary<Guid, string> s_noFaces = new Dictionary<Guid, string>();

    public async Task<MyTeachersPageDto> ReadAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        var mine = await teachers.GetAsync(student, cancellationToken);
        return new MyTeachersPageDto(mine, await ReadFollowedAsync(student, cancellationToken), await ReadSpaceNextAsync(mine.Spaces, cancellationToken));
    }

    public async Task<TeachersNearbyDto> ReadNearbyAsync(PlatformActorId student, bool everywhere, CancellationToken cancellationToken)
    {
        var city = await cities.GetCityAsync(student, cancellationToken);
        var locality = everywhere || string.IsNullOrWhiteSpace(city) ? null : city;
        var people = (await discover.SearchPractitionersAsync(null, null, locality, null, NearbyLimit, cancellationToken)).Where(p => p.ActorId != student.Value).ToList();

        // The spaces and the classes are read together with the people but not for them: either failing leaves the people listed without it.
        IReadOnlyList<StudioDirectoryListItemDto> spaces = [];
        CatalogSchedule? classes = null;
        try
        {
            spaces = (await studios.GetListableStudiosAsync(NearbyLimit, cancellationToken, locality)).Items;
            classes = await schedule.GetCatalogScheduleAsync(
                new CatalogScheduleRequest(
                    [.. people.Select(p => p.ActorId).Distinct()], [.. spaces.Where(s => s.TenantId != Guid.Empty).Select(s => s.TenantId).Distinct()], clock.GetUtcNow()),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The spaces or the schedule of the nearby teachers could not be read");
        }

        var photos = await ReadFacesAsync([.. people.Select(p => new PlatformActorId(p.ActorId))], cancellationToken);
        var teacherRows = people.Select(p =>
        {
            var facts = classes?.ByActor.GetValueOrDefault(p.ActorId);
            var next = facts?.Nearest.FirstOrDefault();
            return new TeacherNearbyDto(
                p.ActorId, p.DisplayName, $"/p/{p.ProfileSlug}", false, [.. p.Disciplines.Select(d => d.Name)], next?.StudioName, facts?.HasOnline ?? false, next?.StartUtc,
                AddressOf(photos.GetValueOrDefault(p.ActorId)));
        });
        var spaceRows = spaces.Select(s => new TeacherNearbyDto(
            s.TenantId, s.Name, $"/s/{s.Slug}", true, [], s.AddressLocality, false, classes?.ByTenant.GetValueOrDefault(s.TenantId)?.Nearest.FirstOrDefault()?.StartUtc, AddressOf(s.LogoRef)));
        return new TeachersNearbyDto(city, [.. teacherRows, .. spaceRows]);
    }

    public async Task<CatalogSubjectSchedule> ReadScheduleAsync(Guid subject, bool isSpace, CancellationToken cancellationToken)
    {
        // A space's card names the hall of the class; a teacher's names the space.
        var read = await schedule.GetCatalogScheduleAsync(
            new CatalogScheduleRequest(isSpace ? [] : [subject], isSpace ? [subject] : [], clock.GetUtcNow(), WithHallNames: isSpace), cancellationToken);
        return (isSpace ? read.ByTenant : read.ByActor).GetValueOrDefault(subject) ?? CatalogSubjectSchedule.Empty;
    }

    public async Task<IReadOnlyList<FollowedPractitionerRow>> SetFavoriteAsync(PlatformActorId student, PlatformActorId teacher, bool favorite, CancellationToken cancellationToken)
    {
        await follows.SetFollowingActorAsync(student, teacher, favorite, cancellationToken);
        return await ReadFollowedAsync(student, cancellationToken);
    }

    private async Task<IReadOnlyList<FollowedPractitionerRow>> ReadFollowedAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        var rows = await followed.GetAsync(student, cancellationToken);
        var photos = await ReadFacesAsync([.. rows.Select(r => r.ActorId)], cancellationToken);
        return [.. rows.Select(r => r with { PhotoUrl = AddressOf(photos.GetValueOrDefault(r.ActorId.Value)) })];
    }

    private async Task<IReadOnlyDictionary<Guid, DateTimeOffset>> ReadSpaceNextAsync(IReadOnlyList<MySpaceRowDto> spaces, CancellationToken cancellationToken)
    {
        if (spaces.Count == 0)
            return new Dictionary<Guid, DateTimeOffset>();

        try
        {
            var read = await schedule.GetCatalogScheduleAsync(new CatalogScheduleRequest([], [.. spaces.Select(s => s.TenantId)], clock.GetUtcNow()), cancellationToken);
            return read.ByTenant.Where(s => s.Value.Nearest.Count > 0).ToDictionary(s => s.Key, s => s.Value.Nearest[0].StartUtc);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The schedule of the person's spaces could not be read");
            return new Dictionary<Guid, DateTimeOffset>();
        }
    }

    // A person with no photo is simply absent: the initials stand.
    private async Task<IReadOnlyDictionary<Guid, string>> ReadFacesAsync(IReadOnlyCollection<PlatformActorId> people, CancellationToken cancellationToken)
    {
        try
        {
            return await faces.GetManyAsync(people, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The faces of the listed teachers could not be read");
            return s_noFaces;
        }
    }

    // A picture is stored as an opaque media key, never an address.
    private static string? AddressOf(string? mediaRef) => string.IsNullOrEmpty(mediaRef) ? null : $"/media/{mediaRef}";
}
