using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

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

    // ADR-0014 (#2454/#3157): each operation resolves its handlers/repository/clients from a fresh DI child
    // scope instead of constructor-injecting them, so overlapping calls on the same Blazor circuit never
    // share (and race on) the one circuit-scoped DbContext — the #2453 hazard. Both public methods open ONE
    // scope and resolve everything (including the shared BuildEventsAsync/ExpandDistribution deps) from it.
    private readonly IServiceScopeFactory _scopeFactory;

    public ProfileHeroClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var eventDetail = sp.GetRequiredService<GetEventDetailHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var taxonomy = sp.GetRequiredService<IDisciplineTaxonomyReader>();

        var profile = await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var subject = TrustSubjectRef.From(actorId);
        var classCount = await sp.GetRequiredService<GetConductedClassCountQueryHandler>()
            .HandleAsync(new GetConductedClassCountQuery(subject), ct)
            .ConfigureAwait(false);

        var conductedRefs = await sp.GetRequiredService<GetConductedOccurrencesBySubjectQueryHandler>()
            .HandleAsync(new GetConductedOccurrencesBySubjectQuery(subject, EventListLimit), ct)
            .ConfigureAwait(false);
        var taughtEvents = await BuildEventsAsync(conductedRefs, eventDetail, tenants, taxonomy, ct).ConfigureAwait(false);

        // Host halls come from the host's own studio tenant — supplied by the page's auth context; a
        // non-host or a missing tenant yields no halls.
        var halls = isHost && hostTenantId is { } hostTid
            ? (await sp.GetRequiredService<GetHallsHandler>().HandleAsync(new GetHallsQuery(new TenantId(hostTid)), ct).ConfigureAwait(false))
                .Select(h => new HallSummary(h.Id, h.Name, h.Capacity)).ToList()
            : (IReadOnlyList<HallSummary>)[];

        var taxonomyEntries = taxonomy.GetAll();
        var disciplineNames = profile.Disciplines
            .Select(d => DisciplineDisplayName.Resolve(d.Name, taxonomyEntries))
            .ToList();
        // Aura HUE (#2063), weighted by practice volume — now read from the persisted per-discipline
        // mastery counter (#4008 / DEC-077) rather than approximated from occurrence history on every
        // render. The three sources are MERGED, not switched between; see MergePracticeUnits.
        var conductedDistribution = await sp.GetRequiredService<GetConductedDisciplineDistributionQueryHandler>()
            .HandleAsync(new GetConductedDisciplineDistributionQuery(subject), ct)
            .ConfigureAwait(false);
        var mastery = await MasteryUnitsAsync(sp, actorId, ct).ConfigureAwait(false);
        var declaredElements = profile.Disciplines
            .Where(d => !string.IsNullOrWhiteSpace(d.Name) && !string.IsNullOrWhiteSpace(d.Element))
            .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Element, StringComparer.OrdinalIgnoreCase);
        var auraWeights = Blend(ExpandDistribution(
            MergePracticeUnits(mastery, conductedDistribution, profile.Disciplines.Select(d => d.Name)),
            taxonomy,
            declaredElements));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        // #2681 — the face comes from the PERSON, not the role. It used to be `profile.AvatarRef`, off the
        // practitioner profile — the same pointer the student path below could never have, because a student
        // has no practitioner profile. Both roles now read the one face, from the one place it always was.
        var avatarRef = await sp.GetRequiredService<IPersonAvatarClient>().GetAsync(actorId, ct).ConfigureAwait(false);

        return new ProfileHeroDto(
            profile.DisplayName,
            profile.Location,
            profile.Bio,
            // #2818 — the OWNER-DECLARED practice years, replacing the CreatedAtUtc-derived value that
            // understated a teacher who practised before joining (canon: docs/ui/components/PractitionerDetail).
            // Null (undeclared) is suppressed by the formatter, same as a sub-one-year derived value was.
            profile.PracticeSinceYear is int practiceSinceYear ? System.Math.Max(0, DateTimeOffset.UtcNow.Year - practiceSinceYear) : null,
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
            Halls: halls,
            DefaultGalleryRef: profile.DefaultGalleryRef);
    }

    public async Task<ProfileHeroDto?> GetStudentHeroAsync(PlatformActorId actorId, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var eventDetail = sp.GetRequiredService<GetEventDetailHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var taxonomy = sp.GetRequiredService<IDisciplineTaxonomyReader>();

        var profile = await sp.GetRequiredService<IStudentClient>().GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);
        if (profile is null)
            return null;

        var subject = TrustSubjectRef.From(actorId);
        var classCount = await sp.GetRequiredService<GetAttendedClassCountQueryHandler>()
            .HandleAsync(new GetAttendedClassCountQuery(subject), ct)
            .ConfigureAwait(false);

        var attendedRefs = await sp.GetRequiredService<GetAttendedOccurrencesBySubjectQueryHandler>()
            .HandleAsync(new GetAttendedOccurrencesBySubjectQuery(subject, EventListLimit), ct)
            .ConfigureAwait(false);
        var attendedEvents = await BuildEventsAsync(attendedRefs, eventDetail, tenants, taxonomy, ct).ConfigureAwait(false);

        // Student disciplines are stored as names. Same merge as the practitioner path above (#4008 /
        // DEC-077): a student's attended occurrences credit the same mastery counter, so the two paths
        // differ only in which occurrences count and where the declared set is read from.
        var attendedDistribution = await sp.GetRequiredService<GetAttendedDisciplineDistributionQueryHandler>()
            .HandleAsync(new GetAttendedDisciplineDistributionQuery(subject), ct)
            .ConfigureAwait(false);
        var mastery = await MasteryUnitsAsync(sp, actorId, ct).ConfigureAwait(false);
        var auraWeights = Blend(ExpandDistribution(
            MergePracticeUnits(mastery, attendedDistribution, profile.DisciplinePreferences),
            taxonomy));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        // #2666 — this was the literal `AvatarRef: null`, and it was the read half of «a student cannot have
        // a face». The write half did not exist either (the avatar hung off PractitionerProfile, which a
        // student does not have), so the constant was not even wrong — there was nothing to return. Now there
        // is: the person's own avatar, which is where the IMAGE always lived (MediaScope.ForPlatform).
        var avatarRef = await sp.GetRequiredService<IPersonAvatarClient>().GetAsync(actorId, ct).ConfigureAwait(false);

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
            profile.DisciplinePreferences
                .Select(name => DisciplineDisplayName.Resolve(name, taxonomy.GetAll()))
                .ToList(),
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
    // Deps are passed in (resolved from the caller's per-op scope, ADR-0014) rather than read from fields —
    // both public methods share this helper within their own scope's DbContext.
    private static async Task<IReadOnlyList<ProfileEventItemDto>> BuildEventsAsync(
        IReadOnlyList<SealedOccurrenceRef> refs,
        GetEventDetailHandler eventDetail,
        ITenantRepository tenants,
        IDisciplineTaxonomyReader taxonomy,
        CancellationToken ct)
    {
        if (refs.Count == 0)
            return [];

        // Batch-resolve each distinct studio (tenant) name once, not per row.
        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in refs.Select(r => r.TenantId).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), ct).ConfigureAwait(false);
            studioNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        var items = new List<ProfileEventItemDto>(refs.Count);
        foreach (var r in refs)
        {
            var detail = await eventDetail
                .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(r.SlotId)), ct)
                .ConfigureAwait(false);
            if (detail is null)
                continue; // slot deleted since the occurrence sealed — drop the row

            var element = detail.Discipline is { Length: > 0 } d && taxonomy.TryGetElement(d, out var el)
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

    private static async Task<IReadOnlyDictionary<string, int>> MasteryUnitsAsync(
        IServiceProvider sp,
        PlatformActorId actorId,
        CancellationToken ct)
    {
        var byActor = await sp.GetRequiredService<GetDisciplineMasteryHandler>()
            .HandleAsync(new GetDisciplineMasteryQuery([actorId]), ct)
            .ConfigureAwait(false);

        return byActor.TryGetValue(actorId, out var units) ? units : new Dictionary<string, int>();
    }

    // #4005 / #4008 — the three practice sources are MERGED, never switched between. The old code took
    // the occurrence distribution WHOLE or the declared set WHOLE, so one sealed occurrence in any
    // discipline made every newly declared discipline invisible — that all-or-nothing switch IS #4005.
    //
    // TRANSITIONAL: `base + occurrence count` stands in for the counter wherever the counter has not been
    // written, because the counter starts empty against a history that already exists and there is no
    // backfill yet (#4018). Both are the same +1-per-completed-event scale, so they are commensurate and
    // Max reads as "the counter, lazily backfilled" — it can only ever raise a weight, never drop one.
    // Once #4018 backfills, the occurrence distribution can be dropped from this path entirely.
    internal static IReadOnlyDictionary<string, int> MergePracticeUnits(
        IReadOnlyDictionary<string, int> mastery,
        IReadOnlyDictionary<string, int> occurrenceDistribution,
        IEnumerable<string> declaredDisciplines)
    {
        var merged = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        void Contribute(string name, int units)
        {
            if (string.IsNullOrWhiteSpace(name))
                return;

            merged[name] = merged.TryGetValue(name, out var existing) ? Math.Max(existing, units) : units;
        }

        // A declared discipline carries its base weight from the moment it is declared — AC1 of #4008,
        // and the half of #4005 that no occurrence data can ever supply.
        foreach (var name in declaredDisciplines)
            Contribute(name, DisciplineMastery.BaseUnitsOnDeclaration);

        foreach (var (name, count) in occurrenceDistribution)
            Contribute(name, DisciplineMastery.BaseUnitsOnDeclaration + count);

        // Mastery supplies MAGNITUDE for disciplines this surface already has a reason to show — never a
        // new discipline of its own. Two defects both come from that restriction being absent:
        //
        //   • The counter is role-BLIND (every Present participant is credited), but it is merged into
        //     role-SCOPED distributions — conducted (Teacher|Host) here, attended (Student) on the student
        //     hero. Without this, a yoga teacher who attends pilates as a student would show pilates on the
        //     hero that is supposed to say what they teach.
        //   • A discipline declared by mistake and removed keeps its granted units forever (the aggregate
        //     has no removal path, by design — mastery is height reached). Gating on the declared set means
        //     withdrawing the claim withdraws it from the aura, while anything actually practised survives
        //     through the occurrence distribution.
        foreach (var (name, units) in mastery)
        {
            if (merged.ContainsKey(name))
                Contribute(name, units);
        }

        return merged;
    }

    // #2093 — turns a discipline→count distribution into the flat one-item-per-occurrence sequence
    // Blend already expects, so the proportional path reuses Blend/Dominant unchanged. Each discipline
    // slug resolves to its element via the taxonomy; an unresolvable slug (removed from the taxonomy
    // since the occurrence sealed) contributes nothing rather than skewing the blend.
    //
    // `declaredElements` is the practitioner's OWN stored element per declared discipline, consulted when
    // the taxonomy cannot resolve the name. Disciplines are validated against the taxonomy at write time
    // only, so a since-retired entry would otherwise erase a discipline the profile still carries — and a
    // single-discipline practitioner's aura would collapse to the neutral default.
    private static IEnumerable<string?> ExpandDistribution(
        IReadOnlyDictionary<string, int> distribution,
        IDisciplineTaxonomyReader taxonomy,
        IReadOnlyDictionary<string, string>? declaredElements = null) =>
        distribution.SelectMany(kv => Enumerable.Repeat(Resolve(kv.Key, taxonomy, declaredElements), kv.Value));

    private static string? Resolve(
        string disciplineName,
        IDisciplineTaxonomyReader taxonomy,
        IReadOnlyDictionary<string, string>? declaredElements)
    {
        if (taxonomy.TryGetElement(disciplineName, out var element))
            return element;

        return declaredElements is not null && declaredElements.TryGetValue(disciplineName, out var stored)
            ? stored
            : null;
    }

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
