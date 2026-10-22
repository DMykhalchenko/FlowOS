// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// One row of the /settings list (boards Settings / DeskSettings, #8354). A row is a GROUP of categories the tree
// already has: it opens the first visible one, and when it names several it renders them stacked in one body, so a
// merged row (board «Інтеграції») never hides a category that used to have its own tab.
public sealed record SettingsListRow(
    string Id,
    SettingsSection Section,
    string LabelKey,
    IReadOnlyList<string> CategoryIds,
    string? Route = null);

// The list the boards draw. A category with no row here (notifications, appearance, security, the teacher's people,
// pages and disciplines …) keeps its `?active=<id>` — it lives in the avatar sheet or in «Меню» on the boards.
public static class SettingsList
{
    public const string WhatsNew = "whats-new";

    private static readonly SettingsListRow[] All =
    [
        new("profile", SettingsSection.Account, "Settings.List.Profile", [SettingsTree.Profile]),
        new(WhatsNew, SettingsSection.Account, "Settings.List.WhatsNew", [], Route: "/me/whats-new"),

        new("payment-methods", SettingsSection.Student, "Settings.List.PaymentMethods", [SettingsTree.PaymentMethods]),

        new("teacher-bookings", SettingsSection.Teacher, "Settings.List.TeacherBookings", [SettingsTree.TeacherBookings]),
        new("teacher-payments", SettingsSection.Teacher, "Settings.List.TeacherPayments", [SettingsTree.TeacherPayments]),
        new("learning-paths", SettingsSection.Teacher, "Settings.List.LearningPaths", [SettingsTree.LearningPaths]),
        new("teacher-integrations", SettingsSection.Teacher, "Settings.List.Integrations", [SettingsTree.GoogleCalendar, SettingsTree.PublicFeed]),
        new("teacher-subscription", SettingsSection.Teacher, "Settings.List.TeacherSubscription", [SettingsTree.TeacherSubscription]),

        new("space-profile", SettingsSection.Space, "Settings.List.SpaceProfile", [SettingsTree.SpaceProfile, SettingsTree.SpacePages]),
        new("space-disciplines", SettingsSection.Space, "Settings.List.SpaceDisciplines", [SettingsTree.SpaceDisciplines]),
        new("space-bookings", SettingsSection.Space, "Settings.List.SpaceBookings", [SettingsTree.SpaceBookings]),
        new("membership-plans", SettingsSection.Space, "Settings.List.MembershipPlans", [SettingsTree.MembershipPlans]),
        new("space-learning-paths", SettingsSection.Space, "Settings.List.LearningPaths", [SettingsTree.SpaceLearningPaths]),
        new("facilitators", SettingsSection.Space, "Settings.List.Facilitators", [SettingsTree.Facilitators]),
        new("rooms", SettingsSection.Space, "Settings.List.Rooms", [SettingsTree.Rooms]),
        new("shop", SettingsSection.Space, "Settings.List.Shop", [SettingsTree.Shop]),
        new("space-payments", SettingsSection.Space, "Settings.List.SpacePayments", [SettingsTree.SpacePayments]),
        new("space-integrations", SettingsSection.Space, "Settings.List.Integrations", [SettingsTree.Integrations, SettingsTree.Telegram, SettingsTree.Messenger]),
        new("space-notification-defaults", SettingsSection.Space, "Settings.List.SpaceNotificationDefaults", [SettingsTree.SpaceNotificationDefaults]),
        new("space-subscription", SettingsSection.Space, "Settings.List.SpaceSubscription", [SettingsTree.SpaceSubscription]),
    ];

    public static IReadOnlyList<SettingsListRow> Every => All;

    // The categories a row opens that this person may see, in the row's own order. A route row has none.
    public static IReadOnlyList<string> VisibleCategories(SettingsListRow row, SettingsTreeContext context) =>
    [
        .. row.CategoryIds
            .Select(SettingsTree.Find)
            .OfType<SettingsNode>()
            .Where(node => SettingsTree.IsVisible(node, context))
            .Select(node => node.Id),
    ];

    // A row shows when its section is visible for the active facet and (for a category row) at least one of its
    // categories is. The route row has no category and follows its section.
    public static IReadOnlyList<SettingsListRow> VisibleFor(SettingsTreeContext context) =>
    [
        .. All.Where(row => IsSectionVisible(row.Section, context)
            && (row.Route is not null || VisibleCategories(row, context).Count > 0)),
    ];

    // The row whose body is showing `categoryId` — null for a category the list has no row for.
    public static SettingsListRow? Find(string categoryId, SettingsTreeContext context) =>
        VisibleFor(context).FirstOrDefault(row => VisibleCategories(row, context).Contains(categoryId, StringComparer.OrdinalIgnoreCase));

    private static bool IsSectionVisible(SettingsSection section, SettingsTreeContext context) => section switch
    {
        SettingsSection.Teacher => context.ActiveFacet == FlowOS.Web.Components.AppFacet.Teacher,
        SettingsSection.Space => context.ActiveFacet == FlowOS.Web.Components.AppFacet.Host && context.HasSpace,
        _ => true,
    };
}
