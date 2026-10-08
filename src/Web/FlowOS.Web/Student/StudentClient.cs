// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Student;

public interface IStudentClient
{
    Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    // #3229 — displayName is carried so the disciplines gate can provision a missing StudentProfile
    // defensively (idempotently) before setting preferences, rather than stranding the account on
    // student.profile_not_found. It is only used when no profile exists yet.
    Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);
    Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken);
    // #3887 — account-settings identity edit.
    Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken);
    // DEC-153 piece 1 — the student's own consent over what teachers with an open channel may see.
    Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public sealed record StudentFeedItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string InstructorDisplayName,
    int CapacityTotal = 0,
    int? CapacityBooked = null,
    string? InstructorPhotoUrl = null,
    string? Location = null,
    Guid? BookingId = null,
    string? DisciplineElement = null,
    // #6833 — see IEventFeedItem.SeriesMore.
    int SeriesMore = 0,
    // #6962 — see IEventFeedItem.CalendarSource.
    CalendarEventSource CalendarSource = CalendarEventSource.Own) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => DisciplineElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    // #5597 / canon §6c — the subject is a CLASS: a real interval that starts and ends, so "has it
    // happened yet" is a question this row has and the past-mark answers.
    bool IEventFeedItem.SubjectIsEventInTime => true;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453/#3396. StudentMeLayout @injects this client, so
// every /me/* page's own load runs concurrently with the layout's: exactly that shape. See ADR-0014, #3455.
public sealed class StudentClient : IStudentClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public StudentClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetStudentProfileHandler>();
        return await handler.HandleAsync(new GetStudentProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
    {
        // Both handlers resolve from ONE scope: the activation writes the profile the preferences step
        // then loads, and a second scope would read it through a different DbContext.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var activateFacet = scope.ServiceProvider.GetRequiredService<ActivateStudentFacetHandler>();
        var setPreferences = scope.ServiceProvider.GetRequiredService<SetStudentDisciplinePreferencesHandler>();

        // #3229 — provision the StudentProfile if it is missing, so an account that reached the onboarding
        // hard-gate without one (e.g. a provisioning path that never ran) is not stranded on
        // student.profile_not_found. ActivateStudentFacet is idempotent — a no-op when the profile exists.
        await activateFacet
            .HandleAsync(new ActivateStudentFacetCommand(actorId, displayName), cancellationToken)
            .ConfigureAwait(false);

        return await setPreferences
            .HandleAsync(new SetStudentDisciplinePreferencesCommand(actorId, disciplines), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetStudentLocationHandler>();
        return await handler.HandleAsync(new SetStudentLocationCommand(actorId, city), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetStudentDisplayNameHandler>();
        return await handler.HandleAsync(new SetStudentDisplayNameCommand(actorId, displayName), cancellationToken).ConfigureAwait(false);
    }

    public async Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<SetStudentTeacherContactDisclosureHandler>();
        return await handler
            .HandleAsync(new SetStudentTeacherContactDisclosureCommand(actorId, kind, rawValue), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var getFollowed = scope.ServiceProvider.GetRequiredService<GetFollowedActorsHandler>();
        var getFeed = scope.ServiceProvider.GetRequiredService<GetStudentFeedHandler>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();

        // #2191 — followed-actor ids now come from FollowEdge (was the retired student→teacher edge), so
        // a follow made from any surface counts. GetStudentFeedQuery still projects only actors with open
        // instructor slots, so non-teaching followees contribute nothing; a teacher you follow from the
        // profile page now also surfaces here (the intended effect of the follow-leg convergence).
        var followedIds = await getFollowed
            .HandleAsync(new GetFollowedActorsQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (followedIds.Count == 0) return [];

        var slots = await getFeed
            .HandleAsync(new GetStudentFeedQuery(followedIds, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        // Batch-resolve unique tenant names. #4952 — a venue-less slot has none; it renders with an
        // empty studio name.
        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in slots.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            studioNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        // #5597 — the instructor's face, the same gap #5565 closed for «Актуальне». These rows named the
        // teacher and left InstructorPhotoUrl at its null default, so «Обране» drew a monogram for someone
        // whose photo the discovery feed renders one cell away. Batched: one query for every face in the
        // feed, not one per row (#2681). Only people who HAVE a face come back — a missing key is «no
        // photo», which FlowCard renders as the initial-letter fallback.
        // #6139 — the row's accent must come from the CLASS's own discipline, not the teacher's; the taxonomy
        // resolves the slug GetStudentFeedQuery now carries into the element FlowCard colours the row with.
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();
        var personAvatar = scope.ServiceProvider.GetRequiredService<IPersonAvatarClient>();
        var faces = await personAvatar
            .GetManyAsync(
                [.. slots
                    .Where(s => s.InstructorActorId.HasValue)
                    .Select(s => new PlatformActorId(s.InstructorActorId!.Value))
                    .Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return slots.Select(s => new StudentFeedItemDto(
            s.Id,
            s.Title,
            s.StartUtc,
            s.EndUtc,
            s.TenantId is { } stid ? studioNames.GetValueOrDefault(stid, string.Empty) : string.Empty,
            s.InstructorDisplayName,
            CapacityTotal: s.CapacityTotal,
            // A bare media ref, not a URL — FlowCard builds /media/{ref} itself (#3328).
            InstructorPhotoUrl: s.InstructorActorId is { } aid && faces.TryGetValue(aid, out var avatarRef)
                ? avatarRef
                : null,
            DisciplineElement: s.Discipline is { Length: > 0 } d && taxonomy.TryGetElement(d, out var el)
                ? el
                : null)).ToList();
    }
}
