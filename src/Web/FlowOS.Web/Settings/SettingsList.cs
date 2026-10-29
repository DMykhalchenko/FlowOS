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

// The list the boards draw (Settings, DeskSettings; #9134): only «Акаунт» is left. The role groups «Учень», «Викладач» and «Простір · Синтез» moved into the «Меню» blocks of their roles
// (LauncherSheet), so every category of theirs has no row here and keeps its `?active=<id>` — a button of «Меню» opens it, with «‹ Назад» to «Меню».
public static class SettingsList
{
    public const string WhatsNew = "whats-new";

    private static readonly SettingsListRow[] All =
    [
        new("profile", SettingsSection.Account, "Settings.List.Profile", [SettingsTree.Profile]),
        new(SettingsTree.Security, SettingsSection.Account, "Disciplines.SectionSecurity", [SettingsTree.Security]),
        new(SettingsTree.Privacy, SettingsSection.Account, "SecuritySettings.SectionPrivacy", [SettingsTree.Privacy]),
        new(WhatsNew, SettingsSection.Account, "Settings.List.WhatsNew", [], Route: "/me/whats-new"),
    ];

    // The one category the «Меню» button «Інтеграції» opens with its siblings: Telegram and Messenger have no button of their own, so they stack under it (board Integrations), as the merged row did.
    private static readonly string[] SpaceIntegrations = [SettingsTree.Integrations, SettingsTree.Telegram, SettingsTree.Messenger];

    // The categories one body renders: the stack a category belongs to, or the category alone.
    public static IReadOnlyList<string> Stack(string categoryId, SettingsTreeContext context) =>
        SpaceIntegrations.Contains(categoryId, StringComparer.OrdinalIgnoreCase)
            ? [.. SpaceIntegrations.Where(id => SettingsTree.Find(id) is { } node && SettingsTree.IsVisible(node, context))]
            : [categoryId];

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

    // A row shows when its section is visible for the person and (for a category row) at least one of its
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
        SettingsSection.Teacher => context.ShowsTeacher,
        SettingsSection.Space => context.ShowsSpace,
        _ => true,
    };
}
