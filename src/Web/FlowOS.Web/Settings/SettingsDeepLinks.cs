// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;

namespace FlowOS.Web.Settings;

// The three legacy settings routes (`/me/settings`, `/practitioner/settings`, `/admin/settings`) survive as
// redirects to the unified `/settings`, so bookmarks and the many emitters of `?active=<old-id>` keep working
// (epic AC «усі deep-link ?active= працюють у новому дереві»; closes #1890). The ids CHANGED, so each legacy
// route carries its own map — the same old id means different things on different routes (`disciplines` is
// the student's own on `/me/settings` and the studio's on `/admin/settings`).
//
// Nothing here may 404: an id with no entry resolves to `null`, and `/settings` falls back to the first visible
// category. The table is mirrored, row for row, in docs/ui/pages/settings/spec.md → «Старі `?active=` → нові».
public static class SettingsDeepLinks
{
    public const string Route = "/settings";

    // «Довіра» is no longer a settings category (#6948, reversing #2323): a settings tree holds things you
    // change, and the ledger is something you read, so it is a private cell of the Teacher feed ring. Both the
    // old `/practitioner/settings?active=trust` and `/settings?active=trust` land there, permanently.
    public const string RetiredTrustId = "trust";
    public const string TrustCellRoute = "/me/feed?group=trust";

    // «Види абонементів» — the membership-plan catalogue — left the «Абонементи» feed cell for a settings category (#6955) and, by the owner's board MembershipPlans (D52-N17, #10946), is a page of its own now: `/admin/memberships/plans`.
    // The retired settings link of the kinds, the `?group=membership-plans` and `?group=memberships&view=plans` feed links all land here, permanently — and not behind a flag: the category's body is gone.
    public const string MembershipPlansRoute = "/admin/memberships/plans";

    // «Ведучі» (#9352): where a space invites a teacher who already has an account — the cell «Практики» and /practitioner/collaborations/new end here. Its own page since #9444 layer 6b (owner 04.11), no longer a settings category.
    public const string LeadersRoute = "/practitioner/instructors";

    // «Запросити викладача» in the header of «Актуальне» (D52-K1, owner 04.11): the same page with the invite search already open.
    public const string LeadersInviteRoute = LeadersRoute + "?invite=1";

    // «Вигляд» (theme, language, the calendar text switch) is no longer a settings category (#7318, D13-N7, DEC-203): it lives on «Профіль» — the account screen. The old `?active=appearance`
    // of every legacy route, and `/settings?active=appearance`, land there, permanently.
    public const string RetiredAppearanceId = "appearance";
    public const string AccountRoute = "/me/account";

    // «Практика» is no longer a settings category either (#6946): the practice qualities are a derived figure that
    // feeds the aura, not something you change. `?active=practice` has no entry on purpose — it resolves to null,
    // so the old link opens `/settings` on its first visible category instead of 404ing.
    // #9134 — the role groups left the settings list for «Меню»; a category keeps its `?active=<id>`, and these old or merged ids land on the one that now carries their body (docs/ui/redesign/settings-redirect-table.md).
    public const string ProfileEditRoute = "/practitioner/profile/edit?active=gallery";

    // D52-N17 (#10622, behind Release.Menu.OwnPages): «Плани навчання» and «Мої викладачі» are pages of their own, no longer settings categories. The old `?active=<id>` leaves `/settings` for them, whoever holds
    // the link — a role that has no such entry reads the page's own «немає доступу», the redirect knows nothing of roles (owner 17.11).
    public const string SpaceLearningPathsRoute = "/admin/learning-paths";
    public const string TeacherLearningPathsRoute = "/practitioner/learning-paths";
    public const string MyTeachersRoute = "/me/teachers";
    public const string SpacePagesRoute = "/admin/content";
    public const string TeacherPagesRoute = "/practitioner/content";

    public static string? OwnPageFor(string? active) => active?.ToLowerInvariant() switch
    {
        SettingsTree.SpaceLearningPaths => SpaceLearningPathsRoute,
        SettingsTree.LearningPaths => TeacherLearningPathsRoute,
        SettingsTree.StudentPeople => MyTeachersRoute,
        SettingsTree.SpacePages => SpacePagesRoute,
        SettingsTree.Pages => TeacherPagesRoute,
        SettingsTree.MembershipPlans => MembershipPlansRoute,
        _ => null,
    };

    // The page an id leaves `/settings` for: «Види абонементів» always (its category is gone, #10946), the other N17 pages only while Release.Menu.OwnPages is lit.
    public static string? OwnPageFor(string? active, bool ownPagesLit) =>
        string.Equals(active, SettingsTree.MembershipPlans, StringComparison.OrdinalIgnoreCase) || ownPagesLit ? OwnPageFor(active) : null;

    // A route an old id leaves `/settings` for: the gallery stays on the practitioner's profile editor (#6958), the practice qualities are gone (#6946).
    public static string? RouteFor(string? active) => active?.ToLowerInvariant() switch
    {
        "gallery" => ProfileEditRoute,
        "practice" => AccountRoute,
        _ => null,
    };

    // The category an old id means for THIS person: `leaders` is the space's «Викладачі», `google` the teacher's calendar, and `payments` / `subscription` — whose id does not say whose — follow the space a person holds.
    public static string? Alias(string? active, SettingsTreeContext context) => active?.ToLowerInvariant() switch
    {
        "leaders" => SettingsTree.Facilitators,
        "google" => SettingsTree.GoogleCalendar,
        "payments" => context.ShowsSpace ? SettingsTree.SpacePayments : SettingsTree.TeacherPayments,
        "subscription" => context.ShowsSpace ? SettingsTree.SpaceSubscription : SettingsTree.TeacherSubscription,
        _ => null,
    };

    public enum LegacyRoute
    {
        Student,
        Practitioner,
        Admin,
    }

    private static readonly Dictionary<string, string> Student = new(StringComparer.OrdinalIgnoreCase)
    {
        ["security"] = SettingsTree.Security,
        ["personalInfo"] = SettingsTree.Profile,
        ["disciplines"] = SettingsTree.Disciplines,
        ["payments"] = SettingsTree.PaymentMethods,
        ["followers"] = SettingsTree.StudentPeople,
        ["teacherChannel"] = SettingsTree.StudentPeople,
        ["notifications"] = SettingsTree.Notifications,
        ["privacy"] = SettingsTree.Privacy,
    };

    private static readonly Dictionary<string, string> Practitioner = new(StringComparer.OrdinalIgnoreCase)
    {
        ["security"] = SettingsTree.Security,
        ["personalInfo"] = SettingsTree.Profile,
        ["disciplines"] = SettingsTree.TeachDisciplines,
        ["clients"] = SettingsTree.TeacherPeople,
        ["followers"] = SettingsTree.TeacherPeople,
        ["bookings"] = SettingsTree.TeacherBookings,
        ["googleCalendar"] = SettingsTree.GoogleCalendar,
        ["payments"] = SettingsTree.TeacherPayments,
        ["subscription"] = SettingsTree.TeacherSubscription,
        ["publicFeed"] = SettingsTree.PublicFeed,
        ["notifications"] = SettingsTree.Notifications,
        ["privacy"] = SettingsTree.Privacy,
    };

    private static readonly Dictionary<string, string> Admin = new(StringComparer.OrdinalIgnoreCase)
    {
        ["security"] = SettingsTree.Security,
        ["personalInfo"] = SettingsTree.Profile,
        ["privacy"] = SettingsTree.Privacy,
        ["studio"] = SettingsTree.SpaceProfile,
        ["spaces"] = SettingsTree.Rooms,
        ["instructors"] = SettingsTree.Facilitators,
        ["disciplines"] = SettingsTree.SpaceDisciplines,
        ["telegram"] = SettingsTree.Telegram,
        ["messenger"] = SettingsTree.Messenger,
        ["payments"] = SettingsTree.SpacePayments,
        ["subscription"] = SettingsTree.SpaceSubscription,
        ["integrations"] = SettingsTree.Integrations,
        // The old host «Сповіщення» stacked the studio defaults ABOVE the personal preferences; the personal
        // half is Акаунт → Сповіщення and the defaults are their own category (H14).
        ["notifications"] = SettingsTree.Notifications,
    };

    public static IReadOnlyDictionary<string, string> MapFor(LegacyRoute route) => route switch
    {
        LegacyRoute.Student => Student,
        LegacyRoute.Practitioner => Practitioner,
        _ => Admin,
    };

    // The new id for an old `?active=` value, or null when the old value is absent or unknown.
    public static string? Translate(LegacyRoute route, string? legacyId) =>
        legacyId is not null && MapFor(route).TryGetValue(legacyId, out var id) ? id : null;

    // The destination a legacy route redirects to: the translated id, and every OTHER query parameter carried
    // over untouched (`messenger=` and `google=` connect outcomes, `gate=`), so a round-trip that lands on an old
    // route loses nothing on the way.
    public static string RedirectTarget(LegacyRoute route, string? query)
    {
        var parameters = string.IsNullOrEmpty(query)
            ? new Dictionary<string, StringValues>()
            : QueryHelpers.ParseQuery(query);

        var legacy = parameters.TryGetValue("active", out var value) ? value.ToString() : null;
        parameters.Remove("active");

        if (route == LegacyRoute.Practitioner && string.Equals(legacy, RetiredTrustId, StringComparison.OrdinalIgnoreCase))
            return TrustCellRoute;

        if (string.Equals(legacy, RetiredAppearanceId, StringComparison.OrdinalIgnoreCase))
            return AccountRoute;

        var target = Translate(route, legacy);
        var rebuilt = new List<KeyValuePair<string, string?>>();
        if (target is not null)
            rebuilt.Add(new("active", target));
        foreach (var (key, values) in parameters)
            foreach (var item in values)
                rebuilt.Add(new(key, item));

        return rebuilt.Count == 0 ? Route : QueryHelpers.AddQueryString(Route, rebuilt);
    }
}
