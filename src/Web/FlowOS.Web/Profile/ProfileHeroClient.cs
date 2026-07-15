using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;

namespace FlowOS.Web.Profile;

public interface IProfileHeroClient
{
    Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, CancellationToken ct);
    Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct);
}

public sealed class ProfileHeroClient : IProfileHeroClient
{
    // Neutral default element when no discipline carries one (matches the persistence-layer fallback).
    private const string DefaultElement = "Wood";

    // How many recent events each profile list shows — the hero is a summary, not the full history.
    private const int EventListLimit = 8;

    private readonly IPractitionerClient _practitioners;
    private readonly IStudentClient _students;
    private readonly GetConductedClassCountQueryHandler _conductedCount;
    private readonly GetAttendedClassCountQueryHandler _attendedCount;
    private readonly GetAttendedOccurrencesBySubjectQueryHandler _attendedList;
    private readonly GetConductedOccurrencesBySubjectQueryHandler _conductedList;
    private readonly GetConductedDisciplineDistributionQueryHandler _conductedDistribution;
    private readonly GetAttendedDisciplineDistributionQueryHandler _attendedDistribution;
    private readonly GetEventDetailHandler _eventDetail;
    private readonly GetHallsHandler _halls;
    private readonly ITenantRepository _tenants;
    private readonly IDisciplineTaxonomyReader _taxonomy;
    private readonly IPersonAvatarClient _personAvatar;

    public ProfileHeroClient(
        IPractitionerClient practitioners,
        IStudentClient students,
        GetConductedClassCountQueryHandler conductedCount,
        GetAttendedClassCountQueryHandler attendedCount,
        GetAttendedOccurrencesBySubjectQueryHandler attendedList,
        GetConductedOccurrencesBySubjectQueryHandler conductedList,
        GetConductedDisciplineDistributionQueryHandler conductedDistribution,
        GetAttendedDisciplineDistributionQueryHandler attendedDistribution,
        GetEventDetailHandler eventDetail,
        GetHallsHandler halls,
        ITenantRepository tenants,
        IDisciplineTaxonomyReader taxonomy,
        IPersonAvatarClient personAvatar)
    {
        _practitioners = practitioners;
        _students = students;
        _conductedCount = conductedCount;
        _attendedCount = attendedCount;
        _attendedList = attendedList;
        _conductedList = conductedList;
        _conductedDistribution = conductedDistribution;
        _attendedDistribution = attendedDistribution;
        _eventDetail = eventDetail;
        _halls = halls;
        _tenants = tenants;
        _taxonomy = taxonomy;
        _personAvatar = personAvatar;
    }

    public async Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, CancellationToken ct)
    {
        var profile = await _practitioners.GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var subject = TrustSubjectRef.From(actorId);
        var classCount = await _conductedCount
            .HandleAsync(new GetConductedClassCountQuery(subject), ct)
            .ConfigureAwait(false);

        var conductedRefs = await _conductedList
            .HandleAsync(new GetConductedOccurrencesBySubjectQuery(subject, EventListLimit), ct)
            .ConfigureAwait(false);
        var taughtEvents = await BuildEventsAsync(conductedRefs, ct).ConfigureAwait(false);

        // Host halls come from the host's own studio tenant — supplied by the page's auth context; a
        // non-host or a missing tenant yields no halls.
        var halls = isHost && hostTenantId is { } hostTid
            ? (await _halls.HandleAsync(new GetHallsQuery(new TenantId(hostTid)), ct).ConfigureAwait(false))
                .Select(h => new HallSummary(h.Id, h.Name, h.Capacity)).ToList()
            : (IReadOnlyList<HallSummary>)[];

        var disciplineNames = profile.Disciplines.Select(d => d.Name).ToList();
        // Aura HUE (#2063), weighted by actual practice volume where it exists (#2093): proportional to
        // Sealed+Present conducted occurrences per discipline, falling back to equal-weight across
        // declared disciplines when there's no occurrence data yet (every practitioner today, until
        // occurrences start carrying a denormalized Discipline — see ActOccurrence.Open).
        var conductedDistribution = await _conductedDistribution
            .HandleAsync(new GetConductedDisciplineDistributionQuery(subject), ct)
            .ConfigureAwait(false);
        var auraWeights = conductedDistribution.Count > 0
            ? Blend(ExpandDistribution(conductedDistribution))
            : Blend(profile.Disciplines.Select(d => d.Element));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        // #2681 — the face comes from the PERSON, not the role. It used to be `profile.AvatarRef`, off the
        // practitioner profile — the same pointer the student path below could never have, because a student
        // has no practitioner profile. Both roles now read the one face, from the one place it always was.
        var avatarRef = await _personAvatar.GetAsync(actorId, ct).ConfigureAwait(false);

        return new ProfileHeroDto(
            profile.DisplayName,
            profile.Location,
            profile.Bio,
            WholeYearsSince(profile.CreatedAtUtc),
            classCount,
            ShowPracticeTime: true,
            ShowGallery: true,
            profile.GalleryRefs,
            avatarRef,
            disciplineNames,
            primaryElement,
            auraWeights,
            isHost,
            profile.Slug,
            AttendedEvents: [],
            TaughtEvents: taughtEvents,
            Halls: halls);
    }

    public async Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct)
    {
        var profile = await _students.GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var subject = TrustSubjectRef.From(actorId);
        var classCount = await _attendedCount
            .HandleAsync(new GetAttendedClassCountQuery(subject), ct)
            .ConfigureAwait(false);

        var attendedRefs = await _attendedList
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(subject, EventListLimit), ct)
            .ConfigureAwait(false);
        var attendedEvents = await BuildEventsAsync(attendedRefs, ct).ConfigureAwait(false);

        // Student disciplines are stored as names — resolve each to its element via the taxonomy, then
        // blend (#2063), weighted by actual attendance volume where it exists (#2093) — see the
        // practitioner path above for the same proportional/fallback reasoning.
        var attendedDistribution = await _attendedDistribution
            .HandleAsync(new GetAttendedDisciplineDistributionQuery(subject), ct)
            .ConfigureAwait(false);
        var auraWeights = attendedDistribution.Count > 0
            ? Blend(ExpandDistribution(attendedDistribution))
            : Blend(profile.DisciplinePreferences.Select(name =>
                _taxonomy.TryGetElement(name, out var element) ? element : null));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        // #2666 — this was the literal `AvatarRef: null`, and it was the read half of «a student cannot have
        // a face». The write half did not exist either (the avatar hung off PractitionerProfile, which a
        // student does not have), so the constant was not even wrong — there was nothing to return. Now there
        // is: the person's own avatar, which is where the IMAGE always lived (MediaScope.ForPlatform).
        var avatarRef = await _personAvatar.GetAsync(actorId, ct).ConfigureAwait(false);

        return new ProfileHeroDto(
            profile.DisplayName,
            profile.Location,
            Bio: null,
            WholeYearsSince(profile.CreatedAtUtc),
            classCount,
            ShowPracticeTime: true,
            ShowGallery: false,
            GalleryRefs: [],
            AvatarRef: avatarRef,
            profile.DisciplinePreferences,
            primaryElement,
            auraWeights,
            IsHost: false,
            Slug: null,
            AttendedEvents: attendedEvents,
            TaughtEvents: [],
            Halls: []);
    }

    // Join each Attendance occurrence ref to its Scheduling event detail + the studio (tenant) name +
    // the real discipline element (via the taxonomy — never a fake title-derived colour). Cross-module
    // stitching lives here in the composition root; Attendance/Scheduling never reference each other.
    private async Task<IReadOnlyList<ProfileEventItemDto>> BuildEventsAsync(IReadOnlyList<SealedOccurrenceRef> refs, CancellationToken ct)
    {
        if (refs.Count == 0)
            return [];

        // Batch-resolve each distinct studio (tenant) name once, not per row.
        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in refs.Select(r => r.TenantId).Distinct())
        {
            var tenant = await _tenants.FindAsync(new TenantId(tenantId), ct).ConfigureAwait(false);
            studioNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        var items = new List<ProfileEventItemDto>(refs.Count);
        foreach (var r in refs)
        {
            var detail = await _eventDetail
                .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(r.SlotId)), ct)
                .ConfigureAwait(false);
            if (detail is null)
                continue; // slot deleted since the occurrence sealed — drop the row

            var element = detail.Discipline is { Length: > 0 } d && _taxonomy.TryGetElement(d, out var el)
                ? el
                : null;

            items.Add(new ProfileEventItemDto(
                SlotId: r.SlotId,
                Title: detail.Title,
                StartUtc: detail.StartUtc,
                EndUtc: detail.EndUtc,
                StudioName: studioNames.GetValueOrDefault(r.TenantId, string.Empty),
                InstructorDisplayName: detail.InstructorDisplayName,
                HallName: detail.HallName,
                CapacityTotal: detail.Capacity,
                DisciplineElement: element));
        }

        return items;
    }

    // #2093 — turns a discipline→count distribution into the flat one-item-per-occurrence sequence
    // Blend already expects, so the proportional path reuses Blend/Dominant unchanged. Each discipline
    // slug resolves to its element via the taxonomy; an unresolvable slug (removed from the taxonomy
    // since the occurrence sealed) contributes nothing rather than skewing the blend.
    private IEnumerable<string?> ExpandDistribution(IReadOnlyDictionary<string, int> distribution) =>
        distribution.SelectMany(kv => Enumerable.Repeat(
            _taxonomy.TryGetElement(kv.Key, out var element) ? element : null, kv.Value));

    // Element blend: group the disciplines' elements (case-insensitive, lowercased for the CSS variant),
    // weight = share of the total. Empty when no element resolves.
    internal static IReadOnlyDictionary<string, double> Blend(IEnumerable<string?> elements)
    {
        var counts = elements
            .Where(e => !string.IsNullOrWhiteSpace(e))
            .GroupBy(e => e!.ToLowerInvariant())
            .ToDictionary(g => g.Key, g => (double)g.Count());
        var total = counts.Values.Sum();
        return total <= 0
            ? new Dictionary<string, double>()
            : counts.ToDictionary(kv => kv.Key, kv => kv.Value / total);
    }

    // The blend's dominant element (highest weight), or the neutral fallback when the blend is empty.
    internal static string Dominant(IReadOnlyDictionary<string, double> blend, string fallback)
        => blend.Count == 0 ? fallback : blend.MaxBy(kv => kv.Value).Key;

    private static int WholeYearsSince(DateTimeOffset from)
    {
        var now = DateTimeOffset.UtcNow;
        var years = now.Year - from.Year;
        if (now < from.AddYears(years))
            years--;
        return years < 0 ? 0 : years;
    }
}
