using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2654 — whoever ENTERS the dock must also EXIT it.
///
/// `ShellDockState` is shell-wide: a component that calls `Dock.Enter(...)` replaces the nav-dock's three
/// keys for the whole circuit. If it never calls `Dock.Exit()`, its keys outlive it — and they did:
/// `PractitionerDetail`, opened from «Досліджуй», left «Закрити | Стежити» sitting at the bottom of
/// /me/settings, offering to follow nobody. `ClientDetail` had the same hole. Neither was even IDisposable.
///
/// `MainLayout` now drops the context on navigation, which is the floor beneath this. But a sheet that closes
/// WITHOUT navigating (a detail pane dismissed in place) still has to hand the dock back itself — the shell
/// cannot see that happen. So both halves are needed, and this guard is the half that a human can forget.
///
/// The rule is deliberately structural rather than behavioural: a rule that must be remembered at each new
/// sheet is not a rule, it is a reminder — and the reminder was missed twice (the same lesson as #2643, where
/// the follow-block filter had to be re-applied by hand in three projections and two forgot).
/// </summary>
public sealed class DockLifetimeGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    // A component may legitimately hold the dock for the lifetime of a whole PAGE and never exit (the page IS
    // the surface, and navigating away is the only way out — which MainLayout now handles). Sheets and bodies
    // rendered INSIDE another surface are the ones that must clean up after themselves.
    private static readonly HashSet<string> PagesThatOwnTheirDockForTheirWholeLife = new(StringComparer.Ordinal)
    {
        // The disciplines hard-gate: it is the surface, it cannot be dismissed, and leaving it is a navigation.
        "DisciplineGate.razor",
    };

    [Fact]
    public void EveryComponentThatEntersTheDock_AlsoExitsIt()
    {
        var offenders = Directory
            .EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Where(f => !PagesThatOwnTheirDockForTheirWholeLife.Contains(Path.GetFileName(f)))
            .Select(f => (File: f, Text: File.ReadAllText(f)))
            .Where(x => Regex.IsMatch(x.Text, @"\bDock\.Enter\s*\("))
            .Where(x => !Regex.IsMatch(x.Text, @"\bDock\.Exit\s*\("))
            .Select(x => Path.GetRelativePath(WebRoot, x.File))
            .OrderBy(x => x)
            .ToList();

        Assert.True(offenders.Count == 0,
            "These components take over the shell's dock and never give it back, so their keys are offered on "
            + "whatever surface comes next (#2654). Exit the dock on dispose:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders.Select(o => "  - " + o)));
    }

    // The assertion that keeps the one above from being a lie: if the scan finds nothing to check, it passes
    // over an empty set — exactly the shape of #2387's platform-scope guard, which was green for its whole
    // life while scanning zero types.
    [Fact]
    public void TheScan_ActuallyFindsComponentsThatUseTheDock()
    {
        var users = Directory
            .EnumerateFiles(WebRoot, "*.razor", SearchOption.AllDirectories)
            .Count(f => Regex.IsMatch(File.ReadAllText(f), @"\bDock\.Enter\s*\("));

        Assert.True(users > 0, "Found no component calling Dock.Enter — the guard above is scanning nothing.");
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
