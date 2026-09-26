using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards the shell law that the nav-dock is <b>exactly three keys</b> — Календар · Меню · Профіль
/// (page-canon §shell, TRC-SHELL-OS-001). Role-specific surfaces (teacher Розклад,
/// host Студія) are projections inside Feed/Calendar, never extra dock items. A fourth key —
/// or a renamed destination — fails here. (The contextual dock that swaps the keys for
/// Закрити/Guide/Save while an editor is open is a separate component and not in scope.)
/// «Меню» replaced «Робочий простір» in #6368: it raises the launcher sheet (docs/ui/pages/workspace/spec.md)
/// and is not a destination, so it is guarded by its class, not by an href.
/// </summary>
public sealed class NavDockThreeKeysGuardTests
{
    private static readonly string FlowDock = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor");

    private static readonly Regex DockKey =
        new(@"class=""dk-key\b", RegexOptions.Compiled);

    // Calendar is a fixed href; «Меню» is a button with no destination; the Профіль key resolves per role
    // (page-canon §5a) to the practitioner profile or the student profile, so both must be present.
    private static readonly string[] FixedDestinations =
        { "/calendar" };

    private static readonly string[] RoleProfileDestinations =
        { "/practitioner/profile", "/me/profile" };

    [Fact]
    public void FlowDock_HasExactlyThreeKeys()
    {
        var markup = File.ReadAllText(FlowDock);
        var keyCount = DockKey.Matches(markup).Count;

        Assert.True(
            keyCount == 3,
            $"The nav-dock must render exactly three keys (Календар · Меню · Профіль); "
            + $"FlowDock.razor declares {keyCount}. Role surfaces are projections inside "
            + $"Feed/Calendar, never extra dock items (page-canon §shell).");
    }

    [Fact]
    public void FlowDock_KeysAreTheCanonicalDestinations()
    {
        var markup = File.ReadAllText(FlowDock);
        var missing = FixedDestinations
            .Where(href => !markup.Contains($"href=\"{href}\""))
            .ToList();

        // The Профіль key is href="@_profileHref"; both role destinations must appear in the resolver.
        missing.AddRange(RoleProfileDestinations.Where(dest => !markup.Contains($"\"{dest}\"")));

        // «Меню» (#6368) raises the launcher sheet rather than linking anywhere.
        if (!markup.Contains("dk-key--menu") || !markup.Contains("<LauncherSheet"))
            missing.Add("«Меню» → LauncherSheet");

        Assert.True(
            missing.Count == 0,
            $"The nav-dock keys must point to the canonical destinations; missing: "
            + $"{string.Join(", ", missing)} (Calendar=/calendar, Меню=LauncherSheet, "
            + $"Profile=/practitioner/profile|/me/profile per role).");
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
