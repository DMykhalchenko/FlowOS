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
