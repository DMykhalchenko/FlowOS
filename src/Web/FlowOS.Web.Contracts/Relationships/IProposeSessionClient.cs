// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// D52-X29 (#11658, boards ProposePick / DeskProposePick) — who a student can address a session request to from «Меню → Навчання →
// Запропонувати». A teacher is always the addressee; a space is only the way to find one and the request's hint (D19-F3).
// Disciplines are catalogue KEYS (ADR-0027) and only those of the teacher — the sheet names them in the reader's language.
public sealed record ProposeTeacher(PlatformActorId ActorId, string Name, IReadOnlyList<string> Disciplines, Guid? SpaceId = null, string? SpaceName = null);

public sealed record ProposeSpace(Guid TenantId, string Name, IReadOnlyList<ProposeTeacher> Teachers, string? LogoRef = null);

public sealed record ProposeChoices(IReadOnlyList<ProposeTeacher> MyTeachers, IReadOnlyList<ProposeSpace> Spaces)
{
    public static readonly ProposeChoices None = new([], []);
}

// «Де» of a request to everyone (board ProposeSheetAll): «Київ · Поділ», or the whole city.
public sealed record ProposePlace(SeekPlace Place, string Label)
{
    public string Key => Place.DistrictSlug is null ? Place.CitySlug : $"{Place.CitySlug}/{Place.DistrictSlug}";
}

public interface IProposeSessionClient
{
    // The cities and districts of cities.json (D52-X63a): the same list a space and a «Шукаю» form pick from.
    IReadOnlyList<ProposePlace> GetPlaces();

    // «Усім викладачам» (D52-X63, #12147 layer 6): an open request, no addressee and no date.
    Task SendToEveryoneAsync(PlatformActorId student, SeekWhen when, SessionFormat format, string? discipline, SeekPlace place, CancellationToken cancellationToken);

    // A request to one teacher with no date (D52-X63l): days and part of day, the space only a hint (D19-F3).
    Task SendToTeacherAsync(PlatformActorId student, PlatformActorId teacher, SeekWhen when, SessionFormat format, string? discipline, TenantId? studioHint, string? note, CancellationToken cancellationToken);

    // The teacher a profile or a calendar prefills (D52-X63m); null when no request can be addressed to them.
    Task<ProposeTeacher?> FindTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken);

    // «Мої викладачі»: the practitioners the student follows; «Через простір»: the spaces the student follows, each with the teachers
    // a request can reach there (an account, a practitioner profile, not hidden everywhere). A teacher of one's own carries the first
    // followed space that lists them — the board's «… · Простір Дихання».
    Task<ProposeChoices> GetChoicesAsync(PlatformActorId student, CancellationToken cancellationToken);

    // «Шукати викладача»: the public catalogue by name.
    Task<IReadOnlyList<ProposeTeacher>> SearchAsync(PlatformActorId student, string text, CancellationToken cancellationToken);
}
