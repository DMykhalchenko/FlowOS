using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Feed;

// Resolves which feed groups an actor sees from their facet roles (claims). Pure — no I/O.
// Order: consumer feed first (Актуальне), then creator surfaces, then relationship feeds.
public static class FeedGroupPolicy
{
    public const string ActualId = "actual";
    public const string DiscoverId = "discover";
    public const string ScheduleId = "schedule";
    public const string SpacesId = "spaces";
    public const string StudioId = "studio";
    public const string PaymentsId = "payments";
    public const string NewStudentsId = "new-students";
    public const string MyTeachersId = "my-teachers";
    public const string MyStudiosId = "my-studios";

    public static IReadOnlyList<FeedGroupDescriptor> Resolve(IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroupDescriptor>();

        if (roles.Contains(FlowOSRoles.Student))
        {
            groups.Add(new FeedGroupDescriptor(ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student));
            // Discover = a ring feed-group of public open slots to explore (#1986), not a standalone page.
            // After Актуальне so the default active (index 0) stays «Актуальне» per component-canon §6a.
            groups.Add(new FeedGroupDescriptor(DiscoverId, "Feed.GroupDiscover", AllowsCreate: false, FeedRole.Discover));
            // «Мої вчителі» — a lens over the followed teachers' upcoming public slots (#2061b, via follow).
            groups.Add(new FeedGroupDescriptor(MyTeachersId, "Feed.GroupMyTeachers", AllowsCreate: false, FeedRole.MyTeachers));
            // «Мої студії» — a lens over the followed studios' upcoming public slots (#2061b2, via follow).
            groups.Add(new FeedGroupDescriptor(MyStudiosId, "Feed.GroupMyStudios", AllowsCreate: false, FeedRole.MyStudios));
        }

        if (roles.Contains(FlowOSRoles.Teacher))
        {
            groups.Add(new FeedGroupDescriptor(ScheduleId, "Feed.GroupSchedule", AllowsCreate: true, FeedRole.Teacher));
            // «Простори» — unclaimed open slots across active collaborations, «Зайняти» as next-move (#2322).
            groups.Add(new FeedGroupDescriptor(SpacesId, "Feed.GroupSpaces", AllowsCreate: false, FeedRole.Spaces));
            groups.Add(new FeedGroupDescriptor(NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents));
        }

        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(StudioId, "Feed.GroupStudio", AllowsCreate: true, FeedRole.Host));

        // «Оплати» — pending payments to collect, «Прийняти» as next-move (#2326). Both practitioner
        // facets can hold it (an independent teacher acting under their own tenant, or a studio-owning
        // host), so it's resolved once via a single OR conditional rather than duplicated inside each
        // facet block above — FeedPage's own ResolveRoles never actually mixes Teacher+Host in one call,
        // but FeedGroupPolicy.Resolve is a pure function callable with any role set (e.g. by a unit test
        // resolving every facet at once), so a per-block Add would yield two "payments" descriptors for
        // that combination. Only rendered when the actor has a resolvable tenant — see
        // DefaultActiveFeedStore.GetGroups's tenantId guard.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments));

        return groups;
    }
}
