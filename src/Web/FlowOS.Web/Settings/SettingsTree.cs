// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;

namespace FlowOS.Web.Settings;

// The four owner-boundary sections of the unified settings tree (docs/ui/pages/settings/spec.md, epic #6941).
public enum SettingsSection
{
    Account,
    Student,
    Teacher,
    Space,
}

// Where a node's label is resolved: most live in PublicResource, the host-only ones still in AdminResource.
public enum SettingsLabelSource
{
    Public,
    Admin,
}

public sealed record SettingsNode(
    string Id,
    SettingsSection Section,
    string LabelKey,
    SettingsLabelSource LabelSource = SettingsLabelSource.Public);

// What decides which categories a person sees. Section visibility is gated on the ACTIVE facet (spec → Behaviour),
// never on held roles: a Host who also holds Teacher sees the teacher section only after switching.
public sealed record SettingsTreeContext(AppFacet ActiveFacet, bool IsIndependentTeacher = false, bool HasSpace = false);

// The tree itself, as data. Every `?active=<id>` is globally unique across all four sections — a deep link
// resolves to exactly one category whichever facets the person holds (spec → Behaviour), so ids that recur
// per facet carry a facet prefix.
public static class SettingsTree
{
    public const string Profile = "profile";
    public const string Security = "security";
    public const string Notifications = "notifications";
    public const string Appearance = "appearance";

    public const string Disciplines = "disciplines";
    public const string PaymentMethods = "payment-methods";
    // «Люди» (#6950) — the student lens: teachers with an open channel · followers, with the contact-disclosure
    // consent above them. It absorbed the student's «Підписники» and «Доступ вчителів».
    public const string StudentPeople = "student-people";

    public const string TeachDisciplines = "teach-disciplines";
    public const string TeacherBookings = "teacher-bookings";
    // Catalogues moved out of the feed (epic principle: an offering lives in settings, an event stays in the feed).
    // «Плани навчання» (#6954): teacher's own plans. «Сторінки» (#6954): teacher's own Content-Hub pages.
    public const string LearningPaths = "learning-paths";
    public const string Pages = "pages";
    public const string GoogleCalendar = "google-calendar";
    public const string PublicFeed = "public-feed";
    public const string TeacherBilling = "teacher-billing";
    // «Люди» (#6950) — the teacher lens: clients · students · followers in one list. «Довіра» left the tree in
    // #6948 and «Практика» in #6946 — see SettingsDeepLinks. The prefix is the tree's own rule (ids are unique
    // across sections); the Space and Student lenses carry `space-people` / `student-people`.
    public const string TeacherPeople = "teacher-people";

    // «Люди» (#6950) — the space lens: the studio's CRM clients · a follower count.
    public const string SpacePeople = "space-people";

    public const string SpaceProfile = "space-profile";
    public const string SpaceDisciplines = "space-disciplines";
    public const string Rooms = "rooms";
    public const string Facilitators = "facilitators";
    public const string SpaceBookings = "space-bookings";
    public const string Telegram = "telegram";
    public const string Messenger = "messenger";
    public const string Integrations = "integrations";
    // «Магазин» — the product catalogue (#6956, §6 rule C). Visible for any Host+Space; the Pro-gate is
    // rendered in the body as a locked state, so the capability stays discoverable off-plan.
    public const string Shop = "shop";
    public const string MembershipPlans = "membership-plans";
    public const string SpaceBilling = "space-billing";
    public const string SpaceNotificationDefaults = "space-notification-defaults";
    // Studio Content-Hub pages catalogue, moved out of the «Сторінки» feed cell (#6954).
    public const string SpacePages = "space-pages";

    private const string AdminSecurity = "Disciplines.SectionSecurity";

    private static readonly SettingsNode[] All =
    [
        new(Profile, SettingsSection.Account, "Settings.Section.Profile"),
        new(Security, SettingsSection.Account, AdminSecurity),
        new(Notifications, SettingsSection.Account, "Settings.Section.Notifications"),
        new(Appearance, SettingsSection.Account, "Settings.Row.Appearance"),

        new(Disciplines, SettingsSection.Student, "Disciplines.SectionDisciplines.Learn"),
        new(PaymentMethods, SettingsSection.Student, "Settings.Section.PaymentMethods"),
        new(StudentPeople, SettingsSection.Student, "Settings.Section.People"),

        new(TeachDisciplines, SettingsSection.Teacher, "Disciplines.SectionDisciplines.Teach"),
        new(TeacherPeople, SettingsSection.Teacher, "Settings.Section.People"),
        new(GoogleCalendar, SettingsSection.Teacher, "Settings.Section.GoogleCalendar"),
        new(TeacherBookings, SettingsSection.Teacher, "Settings.Section.Bookings"),
        new(LearningPaths, SettingsSection.Teacher, "Feed.GroupLearningPaths"),
        new(Pages, SettingsSection.Teacher, "Feed.GroupContent"),
        new(PublicFeed, SettingsSection.Teacher, "Settings.Section.PublicFeed"),
        new(TeacherBilling, SettingsSection.Teacher, "Settings.Section.Billing"),

        new(SpaceProfile, SettingsSection.Space, "Settings.StudioLabel", SettingsLabelSource.Admin),
        new(SpaceDisciplines, SettingsSection.Space, "Disciplines.SectionDisciplines"),
        new(Rooms, SettingsSection.Space, "Settings.SpacesLabel", SettingsLabelSource.Admin),
        new(Facilitators, SettingsSection.Space, "Settings.InstructorsLabel", SettingsLabelSource.Admin),
        new(SpacePeople, SettingsSection.Space, "Settings.Section.People"),
        new(SpaceBookings, SettingsSection.Space, "Settings.Section.Bookings"),
        new(Shop, SettingsSection.Space, "Settings.Section.Shop"),
        new(SpacePages, SettingsSection.Space, "Settings.Section.SpacePages"),
        new(Telegram, SettingsSection.Space, "Settings.TelegramLabel", SettingsLabelSource.Admin),
        new(Messenger, SettingsSection.Space, "Settings.MessengerLabel", SettingsLabelSource.Admin),
        new(Integrations, SettingsSection.Space, "Settings.IntegrationsLabel", SettingsLabelSource.Admin),
        new(MembershipPlans, SettingsSection.Space, "Settings.Section.MembershipPlans"),
        new(SpaceBilling, SettingsSection.Space, "Settings.Section.Billing"),
        new(SpaceNotificationDefaults, SettingsSection.Space, "Settings.Section.StudioNotificationDefaults"),
    ];

    public static IReadOnlyList<SettingsNode> Every => All;

    public static SettingsNode? Find(string? id) =>
        id is null ? null : All.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase));

    // The facet whose section owns a node, or null for Акаунт/Учень, which every facet shows.
    public static AppFacet? OwningFacet(SettingsNode node) => node.Section switch
    {
        SettingsSection.Teacher => AppFacet.Teacher,
        SettingsSection.Space => AppFacet.Host,
        _ => null,
    };

    public static IReadOnlyList<SettingsNode> VisibleFor(SettingsTreeContext context) =>
        [.. All.Where(node => IsVisible(node, context))];

    public static bool IsVisible(SettingsNode node, SettingsTreeContext context) => node.Section switch
    {
        SettingsSection.Account or SettingsSection.Student => true,
        SettingsSection.Teacher => context.ActiveFacet == AppFacet.Teacher && node.Id switch
        {
            PublicFeed or TeacherBilling => context.IsIndependentTeacher,
            _ => true,
        },
        SettingsSection.Space => context.ActiveFacet == AppFacet.Host && context.HasSpace,
        _ => false,
    };

    // The category that satisfies the discipline gate for a facet (page-canon §5, spec → Hard-gates).
    public static string DisciplinesFor(AppFacet facet) => facet switch
    {
        AppFacet.Teacher => TeachDisciplines,
        AppFacet.Host => SpaceDisciplines,
        _ => Disciplines,
    };

    // The first visible category a request that names nothing (or nothing the person can see) lands on.
    public static string DefaultFor(SettingsTreeContext context) =>
        VisibleFor(context).First().Id;

    // Resolves a requested id to the category to open: itself when the person can see it, else the default.
    public static string Resolve(string? requestedId, SettingsTreeContext context)
    {
        var node = Find(requestedId);
        return node is not null && IsVisible(node, context) ? node.Id : DefaultFor(context);
    }
}
