using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards the shell law that the nav-dock is <b>exactly three keys</b> — Робочий простір · Календар ·
/// Профіль (page-canon §shell, TRC-SHELL-OS-001). Role-specific surfaces (teacher Розклад,
/// host Студія) are projections inside Feed/Calendar, never extra dock items. A fourth key —
/// or a renamed destination — fails here. (The contextual dock that swaps the keys for
/// Закрити/Guide/Save while an editor is open is a separate component and not in scope.)
/// Робочий простір replaced Стрічка as the home key in #5335 — see docs/ui/pages/workspace/spec.md.
/// </summary>
public sealed class NavDockThreeKeysGuardTests
{
    private static readonly string FlowDock = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor");

    private static readonly Regex DockKey =
        new(@"class=""dk-key\b", RegexOptions.Compiled);

    // Workspace and Calendar are fixed hrefs; the Профіль key resolves per role (page-canon §5a) to the
    // practitioner profile or the student profile, so both role destinations must be present.
    private static readonly string[] FixedDestinations =
        { "/me/workspace", "/calendar" };

    private static readonly string[] RoleProfileDestinations =
        { "/practitioner/profile", "/me/profile" };

    [Fact]
    public void FlowDock_HasExactlyThreeKeys()
    {
        var markup = File.ReadAllText(FlowDock);
        var keyCount = DockKey.Matches(markup).Count;

        Assert.True(
            keyCount == 3,
            $"The nav-dock must render exactly three keys (Робочий простір · Календар · Профіль); "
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

        Assert.True(
            missing.Count == 0,
            $"The nav-dock keys must point to the canonical destinations; missing: "
            + $"{string.Join(", ", missing)} (Workspace=/me/workspace, Calendar=/calendar, "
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
