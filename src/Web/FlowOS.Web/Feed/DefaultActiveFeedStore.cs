using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

internal sealed class DefaultActiveFeedStore : IActiveFeedStore
{
    private readonly StudentFeedSource _student;
    private readonly TeacherFeedSource _teacher;
    private readonly HostFeedSource _host;
    private readonly NewStudentsFeedSource _newStudents;
    private readonly DiscoveryFeedSource _discovery;
    private readonly FollowedTeachersFeedSource _followedTeachers;
    private readonly FollowedStudiosFeedSource _followedStudios;

    public DefaultActiveFeedStore(
        StudentFeedSource student,
        TeacherFeedSource teacher,
        HostFeedSource host,
        NewStudentsFeedSource newStudents,
        DiscoveryFeedSource discovery,
        FollowedTeachersFeedSource followedTeachers,
        FollowedStudiosFeedSource followedStudios)
    {
        _student = student;
        _teacher = teacher;
        _host = host;
        _newStudents = newStudents;
        _discovery = discovery;
        _followedTeachers = followedTeachers;
        _followedStudios = followedStudios;
    }

    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
        => (from, to) => _student.GetAsync(actorId, from, to);

    // The calendar shows ALL of an actor's events over time — the union of every time-axis event feed
    // they own (bookings as a student + classes they teach + studio events they host), not just the
    // consumer feed. Without this the calendar used GetLoader (student-only), so a teacher/host's own
    // created events never appeared on it (#1985).
    public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        => (from, to) => AggregateAsync(actorId, tenantId, roles, from, to);

    private async Task<IReadOnlyList<IEventFeedItem>> AggregateAsync(
        PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles, DateTimeOffset from, DateTimeOffset to)
    {
        var seen = new HashSet<Guid>();
        var all = new List<IEventFeedItem>();
        foreach (var group in GetGroups(actorId, tenantId, roles))
        {
            // The calendar shows the actor's OWN events. Excluded: NewStudents (a relationship feed, not
            // time-axis) and Discover (public open slots the actor hasn't joined — not their own events).
            if (group.Role is FeedRole.NewStudents or FeedRole.Discover or FeedRole.MyTeachers or FeedRole.MyStudios)
                continue;
            foreach (var item in await group.Loader(from, to))
                if (seen.Add(item.Id))
                    all.Add(item);
        }
        return all;
    }

    public IReadOnlyList<FeedGroup> GetGroups(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroup>();

        foreach (var d in FeedGroupPolicy.Resolve(roles))
        {
            switch (d.Role)
            {
                case FeedRole.Student:
                    groups.Add(Bind(d, (from, to) => _student.GetAsync(actorId, from, to)));
                    break;
                case FeedRole.Teacher:
                    groups.Add(Bind(d, (from, to) => _teacher.GetAsync(actorId, from, to)));
                    break;
                case FeedRole.Host when tenantId.HasValue:
                    groups.Add(Bind(d, (from, to) => _host.GetAsync(tenantId.Value, from, to)));
                    break;
                case FeedRole.NewStudents:
                    // Window params unused — relationship feed is not time-windowed.
                    groups.Add(Bind(d, (_, _) => _newStudents.GetAsync(actorId, CancellationToken.None)));
                    break;
                case FeedRole.Discover:
                    groups.Add(Bind(d, DiscoveryAsync));
                    break;
                case FeedRole.MyTeachers:
                    groups.Add(Bind(d, (from, to) => FollowedTeachersAsync(actorId, from, to)));
                    break;
                case FeedRole.MyStudios:
                    groups.Add(Bind(d, (from, to) => FollowedStudiosAsync(actorId, from, to)));
                    break;
            }
        }

        return groups;
    }

    // DiscoverySlotFeedItemDto : IEventFeedItem, and IReadOnlyList<out T> is covariant, so the awaited
    // list converts directly — no per-item projection needed.
    private async Task<IReadOnlyList<IEventFeedItem>> DiscoveryAsync(DateTimeOffset from, DateTimeOffset to)
        => await _discovery.GetAsync(from, to, CancellationToken.None).ConfigureAwait(false);

    private async Task<IReadOnlyList<IEventFeedItem>> FollowedTeachersAsync(PlatformActorId studentId, DateTimeOffset from, DateTimeOffset to)
        => await _followedTeachers.GetAsync(studentId, from, to, CancellationToken.None).ConfigureAwait(false);

    private async Task<IReadOnlyList<IEventFeedItem>> FollowedStudiosAsync(PlatformActorId studentId, DateTimeOffset from, DateTimeOffset to)
        => await _followedStudios.GetAsync(studentId, from, to, CancellationToken.None).ConfigureAwait(false);

    private static FeedGroup Bind(
        FeedGroupDescriptor d,
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> loader)
        => new(d.Id, d.LabelKey, d.AllowsCreate, d.Role, loader);
}
