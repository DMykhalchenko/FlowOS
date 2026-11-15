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

// The list the boards draw (Settings, DeskSettings; #8354, #9134). With `Release.Shell.MenuBoard` on, only «Акаунт» is left: the role groups «Учень», «Викладач» and «Простір · Синтез» are buttons of the
// «Меню» blocks (LauncherSheet), so a category of theirs has no row and keeps its `?active=<id>`. With the flag off — production until the owner promotes it — the list keeps the role rows, because the buttons
// that replace them are not there to open those categories.
public static class SettingsList
{
    public const string WhatsNew = "whats-new";
    public const string Feedback = "feedback";
    public const string Favourites = "favourites";

    private static readonly SettingsListRow[] AccountRows =
    [
        new("profile", SettingsSection.Account, "Settings.List.Profile", [SettingsTree.Profile]),
        new(WhatsNew, SettingsSection.Account, "Settings.List.WhatsNew", [], Route: "/me/whats-new"),
    ];

    // The account categories the boards give a row of their own once «Меню» owns the role groups (boards Settings, DeskSettings, #9134).
    private static readonly SettingsListRow[] MenuBoardAccountRows =
    [
        new("profile", SettingsSection.Account, "Settings.List.Profile", [SettingsTree.Profile]),
        new(SettingsTree.Security, SettingsSection.Account, "Disciplines.SectionSecurity", [SettingsTree.Security]),
        new(SettingsTree.Privacy, SettingsSection.Account, "SecuritySettings.SectionPrivacy", [SettingsTree.Privacy]),
        new(WhatsNew, SettingsSection.Account, "Settings.List.WhatsNew", [], Route: "/me/whats-new"),
        new(Feedback, SettingsSection.Account, "Settings.List.Feedback", [], Route: Feed.LauncherAccountTiles.FeedbackHref),
    ];

    private static readonly SettingsListRow[] RoleRows =
    [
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
        new("space-integrations", SettingsSection.Space, "Settings.List.Integrations", [SettingsTree.Integrations]),
        new("space-notification-defaults", SettingsSection.Space, "Settings.List.SpaceNotificationDefaults", [SettingsTree.SpaceNotificationDefaults]),
        new("space-access", SettingsSection.Space, "Settings.List.Access", [SettingsTree.SpaceAccess]),
        new("space-subscription", SettingsSection.Space, "Settings.List.SpaceSubscription", [SettingsTree.SpaceSubscription]),
    ];

    private static SettingsListRow Role(string id) => RoleRows.First(r => r.Id == id);

    // «Налаштування» of one place of «Меню» (D52-N9 / D52-N12, boards SettingsPlace*, DeskSettingsPlace*, #9343): the categories of THAT place — level Н of docs/ui/redesign/menu-places-coverage.md — as the list of the page,
    // in place of the account's. Rows of the role list are reused; the few categories the role list never gave a row get one here, labelled by the tree's own key.
    private static readonly SettingsListRow[] SpacePlaceRows =
    [
        Role("space-profile"), Role("space-disciplines"), Role("space-bookings"), Role("membership-plans"), Role("rooms"), Role("facilitators"),
        Role("shop"), Role("space-payments"), Role("space-integrations"), Role("space-notification-defaults"), Role("space-access"), Role("space-subscription"),
    ];

    private static readonly SettingsListRow[] TeachPlaceRows =
    [
        new("teach-disciplines", SettingsSection.Teacher, "Settings.List.TeachDisciplines", [SettingsTree.TeachDisciplines]),   // «Напрями» — the board's word, not the tree's «Дисципліни»
        Role("teacher-bookings"),
        new("teacher-people", SettingsSection.Teacher, "Settings.List.TeacherPeople", [SettingsTree.TeacherPeople]),   // «Люди» — the board's word, not the tree's «Контакти»
        Role("teacher-payments"),
        new("google-calendar", SettingsSection.Teacher, "Settings.Section.GoogleCalendar", [SettingsTree.GoogleCalendar]),
        new("public-feed", SettingsSection.Teacher, "Settings.Section.PublicFeed", [SettingsTree.PublicFeed]),
        new("teacher-notifications", SettingsSection.Teacher, "Settings.Section.Notifications", [SettingsTree.TeacherNotifications]),
        Role("teacher-subscription"),
    ];

    private static readonly SettingsListRow[] LearnPlaceRows =
    [
        new("disciplines", SettingsSection.Student, "Disciplines.SectionDisciplines", [SettingsTree.Disciplines]),
        // «Обране» (D23-T4, DEC-256, boards SettingsPlaceLearn / DeskSettingsPlaceLearn, #7442): it replaces «Підписки»; it has no body of its own and opens the «Обране» cell of the feed.
        new(Favourites, SettingsSection.Student, "Feed.GroupFavorites", [], Route: "/me/feed?group=favorites"),
    ];

    public static IReadOnlyList<SettingsListRow> PlaceRows(SettingsPlace place) => place switch
    {
        SettingsPlace.Space => SpacePlaceRows,
        SettingsPlace.Teach => TeachPlaceRows,
        _ => LearnPlaceRows,
    };

    // The rows of a place this person may open, in order: a category the tree hides from them (a teacher's payouts and public feed are an independent teacher's) gives no row.
    public static IReadOnlyList<SettingsListRow> VisibleForPlace(SettingsPlace place, SettingsTreeContext context) =>
        [.. PlaceRows(place).Where(row => row.Route is not null || VisibleCategories(row, context).Count > 0)];

    private static readonly SettingsListRow[] All = [.. AccountRows, .. RoleRows];

    // The one category the «Меню» button «Інтеграції» opens with its siblings: Telegram and Messenger have no button of their own, so they stack under it (board Integrations), as the merged row did.
    private static readonly string[] SpaceIntegrations = [SettingsTree.Integrations, SettingsTree.Telegram, SettingsTree.Messenger];

    // The categories one body renders when no row names it: the stack a category belongs to, or the category alone. The space's «Інтеграції» is ONE body now (#8318): Telegram and Messenger are the channels block inside it, not siblings of their own.
    public static IReadOnlyList<string> Stack(string categoryId, SettingsTreeContext context) =>
        SpaceIntegrations.Contains(categoryId, StringComparer.OrdinalIgnoreCase)
            ? [.. SpaceIntegrations.Take(1).Where(id => SettingsTree.Find(id) is { } node && SettingsTree.IsVisible(node, context))]
            : [categoryId];

    private static IReadOnlyList<SettingsListRow> Rows(bool menuOwnsRoles) => menuOwnsRoles ? MenuBoardAccountRows : All;

    public static IReadOnlyList<SettingsListRow> Every => [.. All, .. MenuBoardAccountRows.Where(r => All.All(a => a.Id != r.Id))];

    // The categories a row opens that this person may see, in the row's own order. A route row has none.
    public static IReadOnlyList<string> VisibleCategories(SettingsListRow row, SettingsTreeContext context) =>
    [
        .. row.CategoryIds
            .Select(SettingsTree.Find)
            .OfType<SettingsNode>()
            .Where(node => SettingsTree.IsVisible(node, context))
            .Select(node => node.Id),
    ];

    // A row shows when its section is visible for the person and (for a category row) at least one of its
    // categories is. The route row has no category and follows its section.
    public static IReadOnlyList<SettingsListRow> VisibleFor(SettingsTreeContext context, bool menuOwnsRoles = true) =>
    [
        .. Rows(menuOwnsRoles).Where(row => IsSectionVisible(row.Section, context)
            && (row.Route is not null || VisibleCategories(row, context).Count > 0)),
    ];

    // The row whose body is showing `categoryId` — null for a category the list has no row for.
    public static SettingsListRow? Find(string categoryId, SettingsTreeContext context, bool menuOwnsRoles = true) =>
        VisibleFor(context, menuOwnsRoles).FirstOrDefault(row => VisibleCategories(row, context).Contains(categoryId, StringComparer.OrdinalIgnoreCase));

    private static bool IsSectionVisible(SettingsSection section, SettingsTreeContext context) => section switch
    {
        SettingsSection.Teacher => context.ShowsTeacher,
        SettingsSection.Space => context.ShowsSpace,
        _ => true,
    };
}
