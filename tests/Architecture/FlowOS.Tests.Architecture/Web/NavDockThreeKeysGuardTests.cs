using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards the shell law that the nav-dock is <b>exactly three keys</b> — Актуальне · Календар · Меню
/// (D52-K5; page-canon §shell, TRC-SHELL-OS-001). Role-specific surfaces (teacher Розклад,
/// host Студія) are projections inside Feed/Calendar, never extra dock items. A fourth key —
/// or a renamed destination — fails here. (The contextual dock that swaps the keys for
/// Закрити/Guide/Save while an editor is open is a separate component and not in scope.)
/// «Меню» replaced «Робочий простір» in #6368: it raises the launcher sheet (docs/ui/pages/workspace/spec.md)
/// and is not a destination, so it is guarded by its class, not by an href. #6944 (epic #6941) moved «Профіль» to
/// the header account menu and made «Актуальне» a key again, so the profile routes must NOT be dock hrefs.
/// </summary>
public sealed class NavDockThreeKeysGuardTests
{
    private static readonly string FlowDock = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowDock.razor");

    private static readonly Regex DockKey =
        new(@"class=""dk-key\b", RegexOptions.Compiled);

    // Актуальне and Календар are fixed hrefs (Актуальне's is FacetRoutes.Feed, the one home route); «Меню» is
    // a button with no destination.
    private static readonly string[] FixedDestinations =
        { "/calendar" };

    private static readonly string[] ProfileDestinations =
        { "/practitioner/profile", "/me/profile" };

    [Fact]
    public void FlowDock_HasExactlyThreeKeys_AndTheConditionalActionsKey()
    {
        var markup = File.ReadAllText(FlowDock);
        var keyCount = DockKey.Matches(markup).Count;

        // Three fixed keys, plus «Дії» (D52-K5): the fourth is drawn only for a screen that registered page actions (ShellActionsState) and only below 768 px — it is never a destination of its own.
        Assert.True(
            keyCount == 4 && markup.Contains("dk-key dk-key--actions", StringComparison.Ordinal) && markup.Contains("HasActionsKey", StringComparison.Ordinal),
            $"The nav-dock must render exactly three keys (Актуальне · Календар · Меню) and, for a screen with page actions, «Дії»; "
            + $"FlowDock.razor declares {keyCount} dk-key elements. Role surfaces are projections inside "
            + $"Feed/Calendar, never extra dock items (page-canon §shell).");
    }

    [Fact]
    public void FlowDock_KeysAreTheCanonicalDestinations()
    {
        var markup = File.ReadAllText(FlowDock);
        var missing = FixedDestinations
            .Where(href => !markup.Contains($"href=\"{href}\""))
            .ToList();

        // «Актуальне» links to the single feed home route (FacetRoutes.Feed).
        if (!markup.Contains("href=\"@FacetRoutes.Feed\""))
            missing.Add("Актуальне → FacetRoutes.Feed");

        // «Меню» (#6368) raises the launcher sheet rather than linking anywhere.
        if (!markup.Contains("dk-key--menu") || !markup.Contains("<LauncherSheet"))
            missing.Add("«Меню» → LauncherSheet");

        Assert.True(
            missing.Count == 0,
            $"The nav-dock keys must point to the canonical destinations; missing: "
            + $"{string.Join(", ", missing)} (Актуальне=FacetRoutes.Feed, Меню=LauncherSheet, Календар=/calendar).");
    }

    [Fact]
    public void FlowDock_KeysRunActualCalendarMenu()
    {
        var markup = File.ReadAllText(FlowDock);
        var nav = markup[markup.IndexOf("dk-wrap", StringComparison.Ordinal)..];
        var actual = nav.IndexOf("href=\"@FacetRoutes.Feed\"", StringComparison.Ordinal);
        var calendar = nav.IndexOf("href=\"/calendar\"", StringComparison.Ordinal);
        var menu = nav.IndexOf("dk-key--menu", StringComparison.Ordinal);

        Assert.True(
            actual >= 0 && actual < calendar && calendar < menu,
            "The nav-dock keys run left to right Актуальне · Календар · Меню (D52-K5, KeyStyleActual / KeyStyleCalendar); "
            + "«Меню» is no longer the middle key.");
    }

    [Fact]
    public void FlowDock_HasNoProfileKey()
    {
        var markup = File.ReadAllText(FlowDock);
        var profileHrefs = ProfileDestinations.Where(dest => markup.Contains($"\"{dest}\"")).ToList();

        Assert.True(
            profileHrefs.Count == 0,
            $"«Профіль» lives in the header account menu, not the nav-dock (#6944, page-canon §1); "
            + $"FlowDock.razor still names: {string.Join(", ", profileHrefs)}.");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }
        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
