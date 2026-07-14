using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2742 — no `.razor`/`.razor.cs` surface should resolve permissions on its own. Five closed bugs
/// (#637, #1067, #1272, #1831, #2647) share one root cause: a nav/gate/tab check hand-rolls its own
/// `ClaimsPrincipal.IsInRole(...)` independently of the server's `[Authorize(Policy=...)]`, and the
/// two drift the moment either side changes. #2741 built the fix — `IClientPermissionCheck`, a thin
/// wrapper over the SAME `IAuthorizationService`/policy set the server uses — and migrated the three
/// call sites the original audit found (FlowDock, EventDetail, RolesSettingsBody). This guard is what
/// keeps a SIXTH recurrence from being possible: a new `.razor` that reaches for `IsInRole` instead
/// of the primitive fails the build, loudly, before it ships.
///
/// KNOWN LIMIT, stated rather than hidden: migrating the three known offenders did not migrate every
/// PRE-EXISTING `IsInRole` call in src/Web — a wider sweep (grep, not audit) found seven more
/// (NotificationsSettingsBody, StudentMeLayout, MainLayout, CalendarPage, PractitionerProfilePage,
/// FeedPage, ActivateFacetPage). Migrating all seven in the same change that builds the primitive
/// and the guard is exactly the kind of scope creep AGENTS.md asks agents not to do without asking —
/// each site has its own behavioural nuance (facet-switcher logic, menu-role logic) that deserves its
/// own read, not a batch find-replace. They are allowlisted below, same shrinking-allowlist shape as
/// `WebClientScopeIsolationGuardTests`, and tracked for migration in #2745. Remove a name only once
/// its file stops calling `IsInRole` directly; do not add new names to it.
/// </summary>
public sealed class PermissionCheckGuardTests
{
    // #2745 tracks migrating these seven — do not add new names here.
    private static readonly HashSet<string> NotYetMigrated = new(StringComparer.Ordinal)
    {
        "NotificationsSettingsBody.razor",
        "StudentMeLayout.razor",
        "MainLayout.razor",
        "CalendarPage.razor",
        "PractitionerProfilePage.razor",
        "FeedPage.razor",
        "ActivateFacetPage.razor",
    };

    // `ClaimsPrincipal.IsInRole(...)` — the exact shape that drifted from the server policy five
    // times. `UserManager<T>.IsInRoleAsync` (role-membership CRUD, not UI authorization gating) and
    // `IAuthorizationService`/`IClientPermissionCheck` calls are a different shape and do not match.
    private static readonly Regex IsInRoleCall = new(@"\.IsInRole\s*\(", RegexOptions.Compiled);

    private static IEnumerable<string> RazorSourceFiles()
    {
        var root = FindWebRoot();

        return Directory
            .EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal) || f.EndsWith(".razor.cs", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
    }

    private static string FindWebRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Web", "FlowOS.Web");
            if (Directory.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate src/Web/FlowOS.Web from the test output directory.");
    }

    [Fact]
    public void RazorSurfaces_DoNotCallIsInRoleDirectly()
    {
        var offenders = new List<string>();
        var scanned = 0;

        foreach (var file in RazorSourceFiles())
        {
            scanned++;
            var fileName = Path.GetFileName(file);
            if (NotYetMigrated.Contains(fileName)) continue;

            var text = File.ReadAllText(file);
            if (IsInRoleCall.IsMatch(text))
                offenders.Add(fileName);
        }

        // The assertion that makes the assertion mean something (same lesson DomainRejectionGuardTests
        // and PlatformScopeInvariantTests already learned): an empty set passes forever if the scan
        // silently scans nothing.
        Assert.True(scanned > 0, "Found NO .razor/.razor.cs files under src/Web — the scan is not scanning.");

        Assert.True(offenders.Count == 0,
            "These .razor/.razor.cs surfaces call IsInRole directly instead of the shared "
            + "IClientPermissionCheck primitive (#2741) — the exact drift that caused #637, #1067, #1272, "
            + "#1831, #2647. Inject IClientPermissionCheck and call IsAuthorizedAsync(user, AuthorizationPolicies.*) "
            + "instead:\n\n" + string.Join("\n", offenders));
    }

    // The allowlist itself must still name REAL files with a REAL IsInRole call — an entry for a file
    // that was migrated (or renamed/deleted) and never removed would silently stop meaning anything.
    [Fact]
    public void NotYetMigratedAllowlist_NamesFilesThatActuallyCallIsInRole()
    {
        var byName = RazorSourceFiles().ToLookup(Path.GetFileName, StringComparer.Ordinal);
        var stale = new List<string>();

        foreach (var name in NotYetMigrated)
        {
            var matches = byName[name].ToList();
            if (matches.Count == 0 || !matches.Any(f => IsInRoleCall.IsMatch(File.ReadAllText(f))))
                stale.Add(name);
        }

        Assert.True(stale.Count == 0,
            "These NotYetMigrated allowlist entries no longer call IsInRole (migrated, renamed, or "
            + "deleted) — remove them from the allowlist so the guard covers them: " + string.Join(", ", stale));
    }
}
