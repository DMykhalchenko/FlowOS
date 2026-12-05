// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Hiding;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// D52-X29 (#11658, boards ProposePick / DeskProposePick) — who a student can address a session request to from «Меню → Навчання →
// Запропонувати». A teacher is always the addressee; a space is only the way to find one and the request's hint (D19-F3).
// Disciplines are catalogue KEYS (ADR-0027) and only those of the teacher — the sheet names them in the reader's language.
public sealed record ProposeTeacher(PlatformActorId ActorId, string Name, IReadOnlyList<string> Disciplines, Guid? SpaceId = null, string? SpaceName = null);

public sealed record ProposeSpace(Guid TenantId, string Name, IReadOnlyList<ProposeTeacher> Teachers);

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

// ADR-0014 (#2454/#3154): a fresh DI child scope per call, so overlapping calls on one circuit never share its DbContext.
public sealed class ProposeSessionClient : IProposeSessionClient
{
    public const int SearchLimit = 20;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ICityReference _cities;

    public ProposeSessionClient(IServiceScopeFactory scopeFactory, ICityReference cities)
    {
        _scopeFactory = scopeFactory;
        _cities = cities;
    }

    public IReadOnlyList<ProposePlace> GetPlaces() =>
        [.. _cities.All.SelectMany(city => city.Districts
            .Select(d => new ProposePlace(new SeekPlace(city.Slug, d.Slug), $"{city.NameUk} · {d.NameUk}"))
            .Prepend(new ProposePlace(new SeekPlace(city.Slug, null), city.NameUk)))];

    public async Task SendToEveryoneAsync(PlatformActorId student, SeekWhen when, SessionFormat format, string? discipline, SeekPlace place, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeekSessionHandler>().HandleAsync(
            new SeekSessionCommand(student, PractitionerId: null, when, format, Note: null, StudioHint: null, discipline, place), cancellationToken).ConfigureAwait(false);
    }

    public async Task SendToTeacherAsync(PlatformActorId student, PlatformActorId teacher, SeekWhen when, SessionFormat format, string? discipline, TenantId? studioHint, string? note, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SeekSessionHandler>().HandleAsync(
            new SeekSessionCommand(student, teacher, when, format, note, studioHint, discipline), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProposeTeacher?> FindTeacherAsync(PlatformActorId student, PlatformActorId teacher, CancellationToken cancellationToken)
    {
        if (teacher == student)
            return null;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var hidden = await sp.GetRequiredService<ISchedulingHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        if (hidden.Hides(teacher))
            return null;

        var profile = await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(teacher, cancellationToken).ConfigureAwait(false);
        return profile is null || string.IsNullOrWhiteSpace(profile.DisplayName) ? null : Teacher(profile, spaceId: null, spaceName: null);
    }

    public async Task<ProposeChoices> GetChoicesAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var profiles = new Dictionary<Guid, PractitionerProfileDto?>();

        // Sequential, not Task.WhenAll: the repositories may share one scoped context (#2953).
        async Task<PractitionerProfileDto?> ProfileAsync(Guid actor)
        {
            if (!profiles.TryGetValue(actor, out var profile))
                profiles[actor] = profile = await practitioners.GetOwnProfileAsync(new PlatformActorId(actor), cancellationToken).ConfigureAwait(false);
            return profile;
        }

        // #9975, DEC-139 — a person hidden everywhere is on no list of teachers, here as on the space's own page; fail closed while the projection is not ready.
        var hidden = await sp.GetRequiredService<ISchedulingHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);

        var spaces = new List<ProposeSpace>();
        var studios = await sp.GetRequiredService<IEdgeRepository>().GetFollowedStudiosAsync(student, cancellationToken).ConfigureAwait(false);
        if (studios.Count > 0)
        {
            var tenants = sp.GetRequiredService<ITenantRepository>();
            var instructors = sp.GetRequiredService<GetStudioInstructorsHandler>();

            foreach (var studio in studios)
            {
                var tenant = await tenants.FindAsync(studio, cancellationToken).ConfigureAwait(false);
                if (tenant is null || tenant.Status != TenantStatus.Active || string.IsNullOrWhiteSpace(tenant.Name))
                    continue;

                var roster = await instructors.HandleAsync(new GetStudioInstructorsQuery(studio), cancellationToken).ConfigureAwait(false);
                var teachers = new List<ProposeTeacher>();
                foreach (var linked in roster.Select(t => t.LinkedActorId).OfType<Guid>().Distinct())
                {
                    if (linked == student.Value || hidden.Hides(new PlatformActorId(linked)))
                        continue;
                    if (await ProfileAsync(linked).ConfigureAwait(false) is { } profile && !string.IsNullOrWhiteSpace(profile.DisplayName))
                        teachers.Add(Teacher(profile, studio.Value, tenant.Name));
                }

                // A space through which no request can reach anyone is not a way to a teacher.
                if (teachers.Count > 0)
                    spaces.Add(new ProposeSpace(studio.Value, tenant.Name, [.. teachers.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)]));
            }
        }

        // Blockers are already subtracted by the handler (#2643): someone who blocked the student is not offered.
        var followed = await sp.GetRequiredService<GetFollowedActorsHandler>()
            .HandleAsync(new GetFollowedActorsQuery(student), cancellationToken).ConfigureAwait(false);
        var mine = new List<ProposeTeacher>();
        foreach (var actor in followed.Where(a => a != student && !hidden.Hides(a)))
        {
            if (await ProfileAsync(actor.Value).ConfigureAwait(false) is not { } profile || string.IsNullOrWhiteSpace(profile.DisplayName))
                continue;
            var space = spaces.FirstOrDefault(s => s.Teachers.Any(t => t.ActorId == actor));
            mine.Add(Teacher(profile, space?.TenantId, space?.Name));
        }

        return new ProposeChoices(
            [.. mine.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)],
            [.. spaces.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)]);
    }

    public async Task<IReadOnlyList<ProposeTeacher>> SearchAsync(PlatformActorId student, string text, CancellationToken cancellationToken)
    {
        var name = text.Trim();
        if (name.Length == 0)
            return [];

        await using var scope = _scopeFactory.CreateAsyncScope();
        var found = await scope.ServiceProvider.GetRequiredService<IDiscoverClient>()
            .SearchPractitionersAsync(null, null, null, name, SearchLimit, cancellationToken).ConfigureAwait(false);
        return [.. found
            .Where(p => p.ActorId != student.Value && !string.IsNullOrWhiteSpace(p.DisplayName))
            .Select(p => new ProposeTeacher(new PlatformActorId(p.ActorId), p.DisplayName, [.. p.Disciplines.Select(d => d.Name)]))];
    }

    // A teacher's own disciplines (D49) are not catalogue entries, and the request names only a catalogue one.
    private static ProposeTeacher Teacher(PractitionerProfileDto profile, Guid? spaceId, string? spaceName) =>
        new(new PlatformActorId(profile.ActorId), profile.DisplayName, [.. profile.Disciplines.Where(d => !d.IsOwn).Select(d => d.Name)], spaceId, spaceName);
}
