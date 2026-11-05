// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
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
    Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct);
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

    public async Task<ProfileHeroDto?> GetPractitionerHeroAsync(PlatformActorId actorId, bool isHost, Guid? hostTenantId, bool isTeacher, CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var eventDetail = sp.GetRequiredService<GetEventDetailHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var taxonomy = sp.GetRequiredService<IDisciplineTaxonomyReader>();

        var profile = await sp.GetRequiredService<IPractitionerClient>().GetOwnProfileAsync(actorId, ct).ConfigureAwait(false);

        // A HOST IS NOT A PRACTITIONER, AND MUST NOT BE MADE INTO ONE TO HAVE A PROFILE (owner ruling,
        // 2026-08-30). This used to `return null` for anyone with no practitioner profile — and in the
        // product only Teacher activation ever creates one (AccountEndpoints.HandleActivateTeacher), so a
        // host's own «Профіль» dock destination rendered the "no profile yet" empty state, whose only
        // action links to the Teacher-policy'd /practitioner/settings/disciplines: a guaranteed
        // /error/403 (#4735). The demo seed hid it by giving its hosts a practitioner profile
        // (DemoHostActivationScenario), so every screenshot swept a host who had one.
        //
        // The decision keys on ROLE MEMBERSHIP (isTeacher), deliberately NOT on the active facet. It is
        // not a gating question ("which hat is on" — facet, per the #2057/#2583 rule) but a question about
        // what this account CAN own, and a facet cannot answer it: `ActiveFacetState.Active` is still null
        // while a page's own OnInitializedAsync runs, and MainLayout falls back to held[0] (Student) for a
        // host with no stored preference — so keying on it put the 403 back on every fresh circuit and
        // permanently for a host who had never chosen a facet. Measured, after keying it on the facet and
        // believing it fixed: the account that verified the fix simply had ActiveFacetRole='Host' stored.
        //
        // A non-Teacher's hero is assembled from the PERSON and the TENANT instead — #2681's rule ("the
        // face comes from the PERSON, not the role") applied to the rest of the hero, not just the avatar.
        // The practitioner-only fields stay absent rather than fabricated. A TEACHER with no profile still
        // gets null: the empty state is correct there, because creating one IS their next step and the
        // route it offers is one their role can open.
        if (profile is null && isTeacher)
            return null;

        // The account's real name lives on its StudentProfile — every account is provisioned as a Student
        // at registration (#4375), and FlowOSUser holds no display name at all.
        var displayName = profile?.DisplayName
            ?? (await sp.GetRequiredService<IStudentClient>().GetOwnProfileAsync(actorId, ct).ConfigureAwait(false))?.DisplayName
            ?? string.Empty;

        var subject = TrustSubjectRef.From(actorId);
        var classCount = await sp.GetRequiredService<GetConductedClassCountQueryHandler>()
            .HandleAsync(new GetConductedClassCountQuery(subject), ct)
            .ConfigureAwait(false);

        var conductedRefs = await sp.GetRequiredService<GetConductedOccurrencesBySubjectQueryHandler>()
            .HandleAsync(new GetConductedOccurrencesBySubjectQuery(subject, EventListLimit), ct)
            .ConfigureAwait(false);
        var taughtEvents = await BuildEventsAsync(conductedRefs, eventDetail, tenants, taxonomy, sp.GetRequiredService<IPersonAvatarClient>(), ct).ConfigureAwait(false);

        // Host halls come from the host's own studio tenant — supplied by the page's auth context; a
        // non-host or a missing tenant yields no halls.
        var halls = isHost && hostTenantId is { } hostTid
            ? (await sp.GetRequiredService<GetHallsHandler>().HandleAsync(new GetHallsQuery(new TenantId(hostTid)), ct).ConfigureAwait(false))
                .Select(h => new HallSummary(h.Id, h.Name, h.Capacity)).ToList()
            : (IReadOnlyList<HallSummary>)[];

        var taxonomyEntries = taxonomy.GetAll();
        var declaredDisciplines = profile?.Disciplines ?? [];
        var disciplineNames = declaredDisciplines
            .Select(d => DisciplineDisplayName.Resolve(d.Name, taxonomyEntries))
            .ToList();
        // Aura HUE (#2063), weighted by practice volume — read from the persisted per-discipline mastery
        // counter (#4008 / DEC-077), now backfilled for pre-#4008 history (#4018), merged with the
        // declared set so a discipline this surface has no reason to show never appears; see
        // MergePracticeUnits.
        var mastery = await MasteryUnitsAsync(sp, actorId, ct).ConfigureAwait(false);
        var declaredElements = declaredDisciplines
            .Where(d => !string.IsNullOrWhiteSpace(d.Name) && !string.IsNullOrWhiteSpace(d.Element))
            .GroupBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Element, StringComparer.OrdinalIgnoreCase);
        var auraWeights = Blend(ExpandDistribution(
            MergePracticeUnits(mastery, declaredDisciplines.Select(d => d.Name)),
            taxonomy,
            declaredElements));
        var primaryElement = Dominant(auraWeights, DefaultElement);

        // #2681 — the face comes from the PERSON, not the role. It used to be `profile.AvatarRef`, off the
        // practitioner profile — the same pointer the student path below could never have, because a student
        // has no practitioner profile. Both roles now read the one face, from the one place it always was.
        var avatarRef = await sp.GetRequiredService<IPersonAvatarClient>().GetAsync(actorId, ct).ConfigureAwait(false);

        return new ProfileHeroDto(
            displayName,
            profile?.Location,
            profile?.Bio,
            // #2818 — the OWNER-DECLARED practice years, replacing the CreatedAtUtc-derived value that
            // understated a teacher who practised before joining (canon: docs/ui/components/PractitionerDetail).
            // Null (undeclared) is suppressed by the formatter, same as a sub-one-year derived value was.
            profile?.PracticeSinceYear is int practiceSinceYear ? System.Math.Max(0, DateTimeOffset.UtcNow.Year - practiceSinceYear) : null,
            classCount,
            ShowPracticeTime: true,
            // A host with no practitioner profile has no gallery to show and no surface to edit one on:
            // /practitioner/profile/edit writes the practitioner profile and is itself Teacher-policy'd.
            ShowGallery: profile is not null,
            profile?.GalleryRefs ?? [],
            avatarRef,
            disciplineNames,
            primaryElement,
            auraWeights,
            isHost,
            profile?.Slug,
            AttendedEvents: [],
            TaughtEvents: taughtEvents,
            Halls: halls,
            DefaultGalleryRef: profile?.DefaultGalleryRef,
            HasPractitionerProfile: profile is not null,
            IsPublic: profile is not null && profile.Status == nameof(PractitionerStatus.Active),
            ProfileStatus: profile?.Status);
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
        var attendedEvents = await BuildEventsAsync(attendedRefs, eventDetail, tenants, taxonomy, sp.GetRequiredService<IPersonAvatarClient>(), ct).ConfigureAwait(false);

        // Student disciplines are stored as names. Same merge as the practitioner path above (#4008 /
        // #4018 / DEC-077): a student's attended occurrences credit the same mastery counter, so the two
        // paths differ only in where the declared set is read from.
        var mastery = await MasteryUnitsAsync(sp, actorId, ct).ConfigureAwait(false);
        var auraWeights = Blend(ExpandDistribution(
            MergePracticeUnits(mastery, profile.DisciplinePreferences),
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
    // internal, not private — FlowOS.Tests.Component exercises this projection directly
    // (InternalsVisibleTo), the only reachable way to pin what it puts on each row.
    internal static async Task<IReadOnlyList<ProfileEventItemDto>> BuildEventsAsync(
        IReadOnlyList<SealedOccurrenceRef> refs,
        GetEventDetailHandler eventDetail,
        ITenantRepository tenants,
        IDisciplineTaxonomyReader taxonomy,
        // #5597 — the instructor's face, the same gap #5565 closed for «Актуальне». Every row this
        // builder produced left InstructorPhotoUrl at its null default while naming the instructor, so
        // the profile hero drew a monogram for a teacher whose photo the discovery feed renders. The
        // actor id was already on EventDetailDto; only the lookup was missing.
        IPersonAvatarClient personAvatar,
        CancellationToken ct)
    {
        if (refs.Count == 0)
            return [];

        // Batch-resolve each distinct studio (tenant) once, not per row — the name AND the logo, from
        // the same read. #5699: a teacher's own «Де викладає» list is studio-focus (ProfileEventRow
        // spec → API, `Focus="Studio"`), so the row's face is the STUDIO's, and PractitionerProfilePage's
        // RowAvatarRef has always taken that branch — against a field nothing ever wrote, so every such
        // row fell back to a monogram for a studio whose logo the public pages render.
        var studios = new Dictionary<Guid, (string Name, string? LogoRef)>();
        foreach (var tenantId in refs.Select(r => r.TenantId).OfType<Guid>().Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), ct).ConfigureAwait(false);
            studios[tenantId] = (tenant?.Name ?? string.Empty, tenant?.LogoRef);
        }

        var resolved = new List<(SealedOccurrenceRef Ref, EventDetailDto Detail)>(refs.Count);
        foreach (var r in refs)
        {
            var detail = await eventDetail
                .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(r.SlotId)), ct)
                .ConfigureAwait(false);
            if (detail is null)
                continue; // slot deleted since the occurrence sealed — drop the row
            resolved.Add((r, detail));
        }

        // Batched, not per row: a hero lists up to EventListLimit classes and several share an instructor
        // (#2681). Only people who HAVE a face come back — a missing key is «no photo», which FlowCard
        // renders as the initial-letter fallback.
        var faces = await personAvatar
            .GetManyAsync(
                [.. resolved
                    .Where(x => x.Detail.InstructorActorId.HasValue)
                    .Select(x => new PlatformActorId(x.Detail.InstructorActorId!.Value))
                    .Distinct()],
                ct)
            .ConfigureAwait(false);

        var items = new List<ProfileEventItemDto>(resolved.Count);
        foreach (var (r, detail) in resolved)
        {
            var element = detail.Discipline is { Length: > 0 } d && taxonomy.TryGetElement(d, out var el)
                ? el
                : null;
            var face = detail.InstructorActorId is { } instructorActorId && faces.TryGetValue(instructorActorId, out var avatarRef)
                ? avatarRef
                : null;

            var studio = r.TenantId is { } studioTenant ? studios.GetValueOrDefault(studioTenant, (string.Empty, null)) : (Name: string.Empty, LogoRef: (string?)null);

            items.Add(new ProfileEventItemDto(
                SlotId: r.SlotId,
                Title: detail.Title,
                StartUtc: detail.StartUtc,
                EndUtc: detail.EndUtc,
                StudioName: studio.Name,
                InstructorDisplayName: detail.InstructorDisplayName,
                HallName: detail.HallName,
                CapacityTotal: detail.Capacity,
                // Bare media refs, not URLs — the avatar builds /media/{ref} itself (#3328).
                InstructorPhotoUrl: face,
                StudioPhotoUrl: studio.LogoRef,
                DisciplineElement: element,
                PresentCount: r.PresentCount));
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

    // #4005 / #4008 / #4018 — declared-base + persisted counter, merged rather than switched between. The
    // pre-#4008 code took the occurrence distribution WHOLE or the declared set WHOLE, so one sealed
    // occurrence in any discipline made every newly declared discipline invisible — that all-or-nothing
    // switch IS #4005. #4008 introduced a third, TRANSITIONAL source (occurrence distribution, standing in
    // for a not-yet-backfilled counter); #4018 backfilled the counter from history, so that stand-in is
    // gone and this collapses to the two sources below.
    internal static IReadOnlyDictionary<string, int> MergePracticeUnits(
        IReadOnlyDictionary<string, int> mastery,
        IEnumerable<string> declaredDisciplines)
    {
        var merged = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // A declared discipline carries its base weight from the moment it is declared — AC1 of #4008,
        // and the half of #4005 that no occurrence data can ever supply.
        foreach (var name in declaredDisciplines)
        {
            if (!string.IsNullOrWhiteSpace(name))
                merged[name] = DisciplineMastery.BaseUnitsOnDeclaration;
        }

        // Mastery supplies MAGNITUDE for disciplines this surface already has a reason to show — never a
        // new discipline of its own. Two defects both come from that restriction being absent:
        //
        //   • The counter is role-BLIND (every Present participant is credited), but it is merged into a
        //     role-SCOPED declared set — a practitioner's taught disciplines here, a student's attended
        //     preferences on the student hero. Without this, a yoga teacher who attends pilates as a
        //     student would show pilates on the hero that is supposed to say what they teach.
        //   • A discipline declared by mistake and removed keeps its granted units forever (the aggregate
        //     has no removal path, by design — mastery is height reached). Gating on the declared set means
        //     withdrawing the claim withdraws it from the aura, even for a discipline actually practised.
        foreach (var (name, units) in mastery)
        {
            if (merged.ContainsKey(name))
                merged[name] = units;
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
