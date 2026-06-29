namespace FlowOS.Web.Feed;

// The one mapping table from (role, feed group, context) to assist content. Pure — no I/O, no
// localizer — so it is unit-testable in isolation; the rendering component resolves the keys and
// interpolates discipline names. Canon renders: docs/ui/brand-assets/pages/feed-empty-roles.html
// and feed-empty-teacher.html. An undefined combination returns null (the caller renders nothing).
public sealed class RoleBasedFeedAssistProvider : IFeedAssistProvider
{
    private static class Routes
    {
        public const string Activate = "/activate";
        public const string StudentDisciplines = "/me/settings/disciplines";
        public const string Discover = "/discover";
        public const string PractitionerProfile = "/practitioner/profile";
        public const string FindSpace = "/practitioner/find-space";
        public const string CreateClass = "/admin/schedule/new";
        public const string Practitioners = "/admin/practitioners";
        public const string Crm = "/admin/crm";
    }

    // Cards reused across empty barrels and end-of-feed slots.
    private static readonly FeedAssistCard StudentBecomeHost = new(
        "room", "FeedAssist.Ctx.NewRole", "FeedAssist.Student.HostTitle", "FeedAssist.Student.HostDetail", Routes.Activate);

    private static readonly FeedAssistCard StudentBecomeTeacher = new(
        "teacher-profile", "FeedAssist.Ctx.NewRole", "FeedAssist.Student.TeachTitle", "FeedAssist.Student.TeachDetail", Routes.Activate);

    private static readonly FeedAssistCard StudentDiscover = new(
        "search", "FeedAssist.Ctx.Start", "FeedAssist.Student.FindTitle", "FeedAssist.Student.FindDetail", Routes.Discover);

    private static readonly FeedAssistCard PractitionerProfile = new(
        "profile", "FeedAssist.Ctx.Profile", "FeedAssist.Practitioner.ProfileTitle", "FeedAssist.Practitioner.ProfileDetail", Routes.PractitionerProfile);

    private static readonly FeedAssistCard PractitionerJoinStudio = new(
        "studio-collaboration", "FeedAssist.Ctx.Collab", "FeedAssist.Practitioner.JoinTitle", "FeedAssist.Practitioner.JoinDetail", Routes.FindSpace);

    private static readonly FeedAssistCard CreateClass = new(
        "add", "FeedAssist.Ctx.Action", "FeedAssist.Create.Title", "FeedAssist.Create.Detail", Routes.CreateClass);

    private static readonly FeedAssistCard HostInviteTeacher = new(
        "clients", "FeedAssist.Ctx.Team", "FeedAssist.Host.InviteTitle", "FeedAssist.Host.InviteDetail", Routes.Practitioners);

    private static readonly FeedAssistCard NewStudentsCrm = new(
        "clients", "FeedAssist.Ctx.Relationships", "FeedAssist.NewStudents.CrmTitle", "FeedAssist.NewStudents.CrmDetail", Routes.Crm);

    private static readonly FeedAssistLink ChangeDisciplines = new(
        "FeedAssist.Student.ChangeDisciplines", Routes.StudentDisciplines);

    public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context) =>
        context == FeedAssistContext.Empty
            ? Empty(role, feedGroupId)
            : EndOfFeed(role, feedGroupId);

    private static FeedAssistSet? Empty(FeedRole role, string feedGroupId) => (role, feedGroupId) switch
    {
        (FeedRole.Student, FeedGroupPolicy.ActualId) => new FeedAssistSet(
            "FeedAssist.Student.Headline", "FeedAssist.Student.Sub",
            [StudentBecomeHost, StudentBecomeTeacher, StudentDiscover],
            ChangeDisciplines),

        (FeedRole.Teacher, FeedGroupPolicy.ScheduleId) => new FeedAssistSet(
            "FeedAssist.Practitioner.Headline", "FeedAssist.Practitioner.Sub",
            [PractitionerProfile, PractitionerJoinStudio, CreateClass]),

        (FeedRole.Host, FeedGroupPolicy.StudioId) => new FeedAssistSet(
            "FeedAssist.Host.Headline", "FeedAssist.Host.Sub",
            [HostInviteTeacher, CreateClass]),

        // Secondary feed: a single primary card — the most relevant next action for that feed.
        (FeedRole.NewStudents, FeedGroupPolicy.NewStudentsId) => new FeedAssistSet(
            "FeedAssist.NewStudents.Headline", "FeedAssist.NewStudents.Sub",
            [NewStudentsCrm]),

        _ => null,
    };

    // End-of-feed: exactly one focused card — the single primary next action for that feed. Only the
    // event feeds carry a tail slot; the NewStudents relationship feed renders its own greet UI and
    // never requests an end-of-feed assist, so it has no mapping here.
    private static FeedAssistSet? EndOfFeed(FeedRole role, string feedGroupId)
    {
        var card = (role, feedGroupId) switch
        {
            (FeedRole.Student, FeedGroupPolicy.ActualId) => StudentDiscover,
            (FeedRole.Teacher, FeedGroupPolicy.ScheduleId) => CreateClass,
            (FeedRole.Host, FeedGroupPolicy.StudioId) => CreateClass,
            _ => (FeedAssistCard?)null,
        };

        return card is null ? null : new FeedAssistSet("FeedAssist.End.Headline", null, [card]);
    }
}
