// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.People;

/// <summary>What the page «Викладачі» shows, each part in one read (#13923): the app asks for it over a phone's network, where every read is a wait of its own.</summary>
public interface IMyTeachersPageReader
{
    /// <summary>«Мої» and «Обрані». What is only an addition to a row (a photo, the next class of a space) is left out when it cannot be read.</summary>
    Task<MyTeachersPageDto> ReadAsync(PlatformActorId student, CancellationToken cancellationToken);

    /// <summary>«Поруч»: the public teachers and spaces of the person's own city, of every city when <paramref name="everywhere"/> or when the profile names none. The person is not among them.</summary>
    Task<TeachersNearbyDto> ReadNearbyAsync(PlatformActorId student, bool everywhere, CancellationToken cancellationToken);

    /// <summary>The public classes ahead of one teacher or one space, for its card.</summary>
    Task<CatalogSubjectSchedule> ReadScheduleAsync(Guid subject, bool isSpace, CancellationToken cancellationToken);

    /// <summary>Puts a teacher into «Обрані» or takes them out, and answers with the list as it is then.</summary>
    Task<IReadOnlyList<FollowedPractitionerRow>> SetFavoriteAsync(PlatformActorId student, PlatformActorId teacher, bool favorite, CancellationToken cancellationToken);
}

/// <param name="SpaceNext">The nearest public class of a space of «Мої», by the id of the space; a space with none is absent.</param>
/// <param name="SettingsOnly">The page is not released where this was read, and the older list of who sees what stands in its place. Only the app asks: the web reads the flag itself.</param>
public sealed record MyTeachersPageDto(
    MyTeachersDto Mine, IReadOnlyList<FollowedPractitionerRow> Followed, IReadOnlyDictionary<Guid, DateTimeOffset> SpaceNext, bool SettingsOnly = false);

public sealed record TeachersNearbyDto(string? City, IReadOnlyList<TeacherNearbyDto> Rows);

/// <summary>One row of «Поруч» (boards MyTeachersNearby, MyTeachersNearbyFilter): a public teacher or a space of the city, with the nearest class they hold in the public schedule.</summary>
/// <param name="PictureUrl">The address of the photo of the person or of the logo of the space.</param>
public sealed record TeacherNearbyDto(
    Guid Id, string Name, string Href, bool IsSpace, IReadOnlyList<string> Disciplines, string? Place, bool Online, DateTimeOffset? Next, string? PictureUrl = null);
