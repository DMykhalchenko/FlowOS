using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Student;

public interface IStudentClient
{
    Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken);
    Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken);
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
    string? StudioPhotoUrl = null,
    string? Location = null,
    Guid? BookingId = null,
    string? DisciplineElement = null) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => DisciplineElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
}

public sealed class StudentClient : IStudentClient
{
    private readonly GetStudentProfileHandler _get;
    private readonly SetStudentDisciplinePreferencesHandler _setPreferences;
    private readonly SetStudentLocationHandler _setLocation;
    private readonly GetFollowedActorsHandler _getFollowed;
    private readonly GetStudentFeedHandler _getFeed;
    private readonly ITenantRepository _tenants;

    public StudentClient(
        GetStudentProfileHandler get,
        SetStudentDisciplinePreferencesHandler setPreferences,
        SetStudentLocationHandler setLocation,
        GetFollowedActorsHandler getFollowed,
        GetStudentFeedHandler getFeed,
        ITenantRepository tenants)
    {
        _get = get;
        _setPreferences = setPreferences;
        _setLocation = setLocation;
        _getFollowed = getFollowed;
        _getFeed = getFeed;
        _tenants = tenants;
    }

    public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _get.HandleAsync(new GetStudentProfileQuery(actorId), cancellationToken);

    public Task<StudentProfileDto> SetDisciplinePreferencesAsync(PlatformActorId actorId, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
        => _setPreferences.HandleAsync(new SetStudentDisciplinePreferencesCommand(actorId, disciplines), cancellationToken);

    public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
        => _setLocation.HandleAsync(new SetStudentLocationCommand(actorId, city), cancellationToken);

    public async Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        // #2191 — followed-actor ids now come from FollowEdge (was the retired student→teacher edge), so
        // a follow made from any surface counts. GetStudentFeedQuery still projects only actors with open
        // instructor slots, so non-teaching followees contribute nothing; a teacher you follow from the
        // profile page now also surfaces here (the intended effect of the follow-leg convergence).
        var followedIds = await _getFollowed
            .HandleAsync(new GetFollowedActorsQuery(actorId), cancellationToken)
            .ConfigureAwait(false);

        if (followedIds.Count == 0) return [];

        var slots = await _getFeed
            .HandleAsync(new GetStudentFeedQuery(followedIds, from, to), cancellationToken)
            .ConfigureAwait(false);

        if (slots.Count == 0) return [];

        // Batch-resolve unique tenant names.
        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in slots.Select(s => s.TenantId).Distinct())
        {
            var tenant = await _tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            studioNames[tenantId] = tenant?.Name ?? string.Empty;
        }

        return slots.Select(s => new StudentFeedItemDto(
            s.Id,
            s.Title,
            s.StartUtc,
            s.EndUtc,
            studioNames.GetValueOrDefault(s.TenantId, string.Empty),
            s.InstructorDisplayName,
            CapacityTotal: s.CapacityTotal)).ToList();
    }
}
