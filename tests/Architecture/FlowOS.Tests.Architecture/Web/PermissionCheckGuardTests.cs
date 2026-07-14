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
/// #2741 also missed seven PRE-EXISTING `IsInRole` calls beyond the three originally audited
/// (NotificationsSettingsBody, StudentMeLayout, MainLayout, CalendarPage, PractitionerProfilePage,
/// FeedPage, ActivateFacetPage) — allowlisted at first (same shrinking-allowlist shape as
/// `WebClientScopeIsolationGuardTests`) rather than batch-migrated in the same change, since each had
/// its own behavioural nuance (facet-switcher logic, menu-role logic) worth its own read. #2745
/// migrated all seven; the allowlist below is empty on purpose — do not add names to it. A new
/// `.razor` reaching for `IsInRole` now fails the guard immediately, with no allowlist escape hatch.
/// </summary>
public sealed class PermissionCheckGuardTests
{
    // #2745 migrated the last of the pre-existing offenders — empty on purpose, do not add names here.
    private static readonly HashSet<string> NotYetMigrated = new(StringComparer.Ordinal);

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
}
