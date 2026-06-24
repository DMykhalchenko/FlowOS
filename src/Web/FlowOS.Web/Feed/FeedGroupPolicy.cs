using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Feed;

// Resolves which feed groups an actor sees from their facet roles (claims). Pure — no I/O.
// Order is canonical: consumer feed first (Актуальне), then the actor's own surfaces.
// «Нові учні» (a relationship feed, distinct item shape) is intentionally not here yet.
public static class FeedGroupPolicy
{
    public const string ActualId = "actual";
    public const string ScheduleId = "schedule";
    public const string StudioId = "studio";

    public static IReadOnlyList<FeedGroupDescriptor> Resolve(IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroupDescriptor>();

        if (roles.Contains(FlowOSRoles.Student))
            groups.Add(new FeedGroupDescriptor(ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student));

        if (roles.Contains(FlowOSRoles.Teacher))
            groups.Add(new FeedGroupDescriptor(ScheduleId, "Feed.GroupSchedule", AllowsCreate: true, FeedRole.Teacher));

        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(StudioId, "Feed.GroupStudio", AllowsCreate: true, FeedRole.Host));

        return groups;
    }
}
