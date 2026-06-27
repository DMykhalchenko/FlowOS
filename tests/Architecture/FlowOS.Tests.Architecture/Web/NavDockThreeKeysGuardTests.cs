using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards the shell law that the nav-dock is <b>exactly three keys</b> — Стрічка · Календар ·
/// Профіль (page-canon §shell, TRC-SHELL-OS-001). Role-specific surfaces (teacher Розклад,
/// host Студія) are projections inside Feed/Calendar, never extra dock items. A fourth key —
/// or a renamed destination — fails here. (The contextual dock that swaps the keys for
/// Закрити/Guide/Save while an editor is open is a separate component and not in scope.)
/// </summary>
public sealed class NavDockThreeKeysGuardTests
{
    private static readonly string FlowDock = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Shared", "FlowDock.razor");

    private static readonly Regex DockKey =
        new(@"class=""dk-key\b", RegexOptions.Compiled);

    private static readonly string[] CanonicalDestinations =
        { "/me/feed", "/calendar", "/practitioner/profile" };

    [Fact]
    public void FlowDock_HasExactlyThreeKeys()
    {
        var markup = File.ReadAllText(FlowDock);
        var keyCount = DockKey.Matches(markup).Count;

        Assert.True(
            keyCount == 3,
            $"The nav-dock must render exactly three keys (Стрічка · Календар · Профіль); "
            + $"FlowDock.razor declares {keyCount}. Role surfaces are projections inside "
            + $"Feed/Calendar, never extra dock items (page-canon §shell).");
    }

    [Fact]
    public void FlowDock_KeysAreTheCanonicalDestinations()
    {
        var markup = File.ReadAllText(FlowDock);
        var missing = CanonicalDestinations
            .Where(href => !markup.Contains($"href=\"{href}\""))
            .ToArray();

        Assert.True(
            missing.Length == 0,
            $"The nav-dock keys must point to the canonical destinations; missing: "
            + $"{string.Join(", ", missing)} (Feed=/me/feed, Calendar=/calendar, Profile=/practitioner/profile).");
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
