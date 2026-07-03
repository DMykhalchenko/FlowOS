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

    public DefaultActiveFeedStore(
        StudentFeedSource student,
        TeacherFeedSource teacher,
        HostFeedSource host,
        NewStudentsFeedSource newStudents)
    {
        _student = student;
        _teacher = teacher;
        _host = host;
        _newStudents = newStudents;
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
            // Only time-axis event feeds belong on the calendar; the NewStudents relationship feed is not one.
            if (group.Role == FeedRole.NewStudents)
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
            }
        }

        return groups;
    }

    private static FeedGroup Bind(
        FeedGroupDescriptor d,
        Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> loader)
        => new(d.Id, d.LabelKey, d.AllowsCreate, d.Role, loader);
}
