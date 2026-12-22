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

// What decides which categories a person sees. A section shows when its facet is active OR the person holds the
// role: nothing in the shell switches the facet any more (the role badge and «Ролі» group are gone, DEC-203 / #8337),
// so gating on the active facet alone hid «Простір» from a Teacher who also hosts (#8458).
public sealed record SettingsTreeContext(
    AppFacet ActiveFacet,
    bool IsIndependentTeacher = false,
    bool HasSpace = false,
    bool HoldsTeacher = false,
    bool HoldsHost = false,
    // DEC-257 / #9859 — an ADMINISTRATOR of the space is not its owner: «Оплата» and «Тариф і рахунки» are not shown to them (boards SettingsPlaceSpaceAdmin, DeskIntegrationsAdmin). True by default: a person with no
    // space, and every caller that has not asked, see what they always saw.
    bool IsSpaceOwner = true)
{
    public bool ShowsTeacher => HoldsTeacher || ActiveFacet == AppFacet.Teacher;

    public bool ShowsSpace => (HoldsHost || ActiveFacet == AppFacet.Host) && HasSpace;
}

// The tree itself, as data. Every `?active=<id>` is globally unique across all four sections — a deep link
// resolves to exactly one category whichever facets the person holds (spec → Behaviour), so ids that recur
// per facet carry a facet prefix.
public static class SettingsTree
{
    public const string Profile = SettingsCategoryIds.Profile;
    public const string Security = SettingsCategoryIds.Security;
    // «Приватність» (board Privacy, #8354) — cookie · copy of the data · deletion. Reached from the «Приватність ›» row of «Безпека»,
    // which is where it was folded in as an accordion until then; it has no row in the list.
    public const string Privacy = "privacy";
    public const string Notifications = "notifications";

    // D52-K12 (board SettingsInterface): the feel of the interface — for now one row, «Звук натискань».
    public const string Interface = "interface";

    public const string Disciplines = SettingsCategoryIds.Disciplines;
    public const string PaymentMethods = "payment-methods";
    // «Викладачі» (#6950, renamed from «Люди» by #7118) — the student lens: teachers with an open channel, with the
    // contact-disclosure consent above them. It absorbed the student's «Підписники» and «Доступ вчителів».
    public const string StudentPeople = "student-people";

    public const string TeachDisciplines = "teach-disciplines";
    public const string TeacherBookings = "teacher-bookings";
    // The teacher's own notifications (#7117) — role-scoped: they appear because the role is held, not through a filter.
    public const string TeacherNotifications = "teacher-notifications";
    // Catalogues moved out of the feed (epic principle: an offering lives in settings, an event stays in the feed).
    // «Плани навчання» (#6954): teacher's own plans. «Сторінки» (#6954): teacher's own Content-Hub pages.
    public const string LearningPaths = "learning-paths";
    public const string Pages = "pages";
    public const string GoogleCalendar = "google-calendar";
    public const string PublicFeed = "public-feed";
    // «Налаштування платежів» and «Підписка і тарифи» are two categories, not one «Білінг» (#7064 reversing #6953):
    // acquiring (how the subject RECEIVES money) and the platform subscription (what the subject PAYS FlowOS) are
    // different payment contexts. The old `teacher-billing` / `space-billing` ids redirect to the payments pair.
    public const string TeacherPayments = "teacher-payments";
    public const string TeacherSubscription = "teacher-subscription";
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
    public const string SpacePayments = "space-payments";
    public const string SpaceSubscription = "space-subscription";
    public const string SpaceNotificationDefaults = "space-notification-defaults";
    // «Доступи» (DEC-257, D23-K2): the owner and the administrators of the space. Visible to both; an administrator reads it only.
    public const string SpaceAccess = "space-access";
    // Studio Content-Hub pages catalogue, moved out of the «Сторінки» feed cell (#6954).
    public const string SpacePages = "space-pages";
    public const string SpaceLearningPaths = "space-learning-paths";

    // `teacher-billing` / `space-billing` shipped for a few days (#6953) before the split (#7064), so a bookmark or a
    // return URL may still carry them. They land on the payments category — the half that holds the connections an
    // OAuth / e-mail return would be about.
    private static readonly Dictionary<string, string> RetiredIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["teacher-billing"] = TeacherPayments,
        ["space-billing"] = SpacePayments,
    };

    private const string AdminSecurity = "Disciplines.SectionSecurity";

    private static readonly SettingsNode[] All =
    [
        new(Profile, SettingsSection.Account, "Settings.Section.Profile"),
        new(Security, SettingsSection.Account, AdminSecurity),
        new(Privacy, SettingsSection.Account, "SecuritySettings.SectionPrivacy"),
        new(Notifications, SettingsSection.Account, "Settings.Section.Notifications"),
        new(Interface, SettingsSection.Account, "Settings.Section.Interface"),

        new(Disciplines, SettingsSection.Student, "Disciplines.SectionDisciplines"),
        new(PaymentMethods, SettingsSection.Student, "Settings.Section.PaymentMethods"),
        new(StudentPeople, SettingsSection.Student, "Settings.Section.Teachers"),

        new(TeachDisciplines, SettingsSection.Teacher, "Disciplines.SectionDisciplines.Teach"),
        new(TeacherPeople, SettingsSection.Teacher, "Settings.Section.Contacts"),
        new(GoogleCalendar, SettingsSection.Teacher, "Settings.Section.GoogleCalendar"),
        new(TeacherBookings, SettingsSection.Teacher, "Settings.Section.Bookings"),
        new(TeacherNotifications, SettingsSection.Teacher, "Settings.Section.Notifications"),
        new(LearningPaths, SettingsSection.Teacher, "Feed.GroupLearningPaths"),
        new(Pages, SettingsSection.Teacher, "Feed.GroupContent"),
        new(PublicFeed, SettingsSection.Teacher, "Settings.Section.PublicFeed"),
        new(TeacherPayments, SettingsSection.Teacher, "Settings.Section.Payments"),
        new(TeacherSubscription, SettingsSection.Teacher, "Settings.Section.Subscription"),

        new(SpaceProfile, SettingsSection.Space, "Settings.StudioLabel", SettingsLabelSource.Admin),
        new(SpaceDisciplines, SettingsSection.Space, "Disciplines.SectionDisciplines"),
        new(Rooms, SettingsSection.Space, "Settings.SpacesLabel", SettingsLabelSource.Admin),
        new(Facilitators, SettingsSection.Space, "Settings.InstructorsLabel", SettingsLabelSource.Admin),
        new(SpacePeople, SettingsSection.Space, "Settings.Section.People"),
        new(SpaceBookings, SettingsSection.Space, "Settings.Section.Bookings"),
        new(MembershipPlans, SettingsSection.Space, "Settings.Section.MembershipPlans"),
        new(Shop, SettingsSection.Space, "Settings.Section.Shop"),
        new(SpacePages, SettingsSection.Space, "Settings.Section.SpacePages"),
        new(SpaceLearningPaths, SettingsSection.Space, "Settings.Section.SpaceLearningPaths"),
        new(Telegram, SettingsSection.Space, "Settings.TelegramLabel", SettingsLabelSource.Admin),
        new(Messenger, SettingsSection.Space, "Settings.MessengerLabel", SettingsLabelSource.Admin),
        new(Integrations, SettingsSection.Space, "Settings.IntegrationsLabel", SettingsLabelSource.Admin),
        new(SpacePayments, SettingsSection.Space, "Settings.Section.Payments"),
        new(SpaceSubscription, SettingsSection.Space, "Settings.Section.Subscription"),
        new(SpaceNotificationDefaults, SettingsSection.Space, "Settings.Section.StudioNotificationDefaults"),
        new(SpaceAccess, SettingsSection.Space, "Settings.Section.Access"),
    ];

    public static IReadOnlyList<SettingsNode> Every => All;

    // Find is also what MainLayout asks to pick the facet a deep link belongs to, so the retired ids resolve here
    // and not only in Resolve — otherwise a `teacher-billing` link opened under the Host facet would not switch it.
    public static SettingsNode? Find(string? id)
    {
        if (id is null)
            return null;

        var current = RetiredIds.TryGetValue(id, out var renamed) ? renamed : id;
        return All.FirstOrDefault(n => string.Equals(n.Id, current, StringComparison.OrdinalIgnoreCase));
    }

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
        SettingsSection.Teacher => context.ShowsTeacher && node.Id switch
        {
            PublicFeed or TeacherPayments or TeacherSubscription => context.IsIndependentTeacher,
            _ => true,
        },
        SettingsSection.Space => context.ShowsSpace && (context.IsSpaceOwner || node.Id is not (SpacePayments or SpaceSubscription)),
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

    // Whether the request names a category this person can see — the page opens its body only then; otherwise a
    // narrow screen shows the list and a wide one falls back to the default category.
    public static bool IsVisibleRequest(string? requestedId, SettingsTreeContext context) =>
        Find(requestedId) is { } node && IsVisible(node, context);

    // Resolves a requested id to the category to open: itself when the person can see it, else the default.
    public static string Resolve(string? requestedId, SettingsTreeContext context)
    {
        var node = Find(requestedId);
        return node is not null && IsVisible(node, context) ? node.Id : DefaultFor(context);
    }
}
