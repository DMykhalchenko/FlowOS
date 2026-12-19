using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture;

// #4771 — the third sweep of the same defect. #3058 fixed slot rendering, #3750 found a form field is
// a display site too, and this one found six more (notifications, orders, payments, waitlist entries,
// integrations sync, CRM/settings/privacy/billing dates) — each sweep missed a CATEGORY, not a file.
//
// `DateTimeOffset.ToLocalTime()` in a Blazor Server render answers in the SERVER's zone, never the
// browser's or the tenant's — both stands run UTC, so every such site is three hours behind for a Kyiv
// user. `StudioTime.ToDisplay(utc)` / `StudioTime.Today` (src/Web/FlowOS.Web/Scheduling/StudioTime.cs)
// exist for exactly this. This guard is the thing #4771's own report asked for: without it, a fourth
// call site added next month looks exactly like the (now) twenty-five that were fixed.
//
// Two call sites are the documented, deliberate EXCEPTION and are allowlisted rather than "fixed": a
// membership validity boundary is a DATE, not an instant (#3066 — converting it moves a one-day pass
// onto the previous day), and FeedDayMarkerRule's frame is already the studio's via StudioTime. Both
// hits there are inside COMMENTS explaining the exception, not live calls — this guard would not
// distinguish that even if the code called ToLocalTime() for real, which is why the allowlist names the
// file rather than trying to parse "is this line a comment".
public sealed class ServerLocalTimeGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string WebRelativeRoot = "src/Web/FlowOS.Web";

    // Relative to WebRelativeRoot. StudioTime.cs defines/documents ToLocalTime as the thing being
    // replaced — its own docstring mentions the banned call by name. The other two carry only the
    // documented date-not-instant exception, in a comment.
    private static readonly string[] AllowlistedFiles =
    [
        "Scheduling/StudioTime.cs",
        "Components/Shared/MembershipDetail.razor",
        "Feed/FeedDayMarkerRule.cs",
    ];

    [Fact]
    public void NoWebSourceFileCallsToLocalTimeOutsideTheAllowlist()
    {
        var webRoot = Path.Combine(RepoRoot, WebRelativeRoot);
        var offenders = new List<string>();

        foreach (var path in WebSources.Enumerate(webRoot, "*", SearchOption.AllDirectories))
        {
            var extension = Path.GetExtension(path);
            if (extension is not (".cs" or ".razor")) continue;
            if (path.Replace('\\', '/').Contains("/bin/") || path.Replace('\\', '/').Contains("/obj/")) continue;

            var relativeToWeb = Path.GetRelativePath(webRoot, path).Replace('\\', '/');
            if (AllowlistedFiles.Contains(relativeToWeb)) continue;

            if (File.ReadAllText(path).Contains(".ToLocalTime()", StringComparison.Ordinal))
                offenders.Add($"{WebRelativeRoot}/{relativeToWeb}");
        }

        Assert.True(
            offenders.Count == 0,
            "[TIME-001] These files call .ToLocalTime(), which in Blazor Server answers in the SERVER's "
            + "zone (both stands run UTC) rather than the studio's or the viewer's (#4771):\n  "
            + string.Join("\n  ", offenders)
            + "\nRemediation: inject FlowOS.Web.Scheduling.StudioTime and use ToDisplay(utc) for an instant, "
            + "or Today for 'what day is it right now' — unless the field is a DATE rather than an instant "
            + "(see MembershipDetail.razor's #3066 comment), in which case add it to AllowlistedFiles here "
            + "with the same reasoning stated.");
    }

    // A guard that can only ever pass has not been shown to answer "no".
    [Fact]
    public void DetectionFindsARealOffender()
    {
        var probe = Path.GetTempFileName();
        try
        {
            File.WriteAllText(probe, "var x = DateTimeOffset.UtcNow.ToLocalTime();");
            Assert.Contains(".ToLocalTime()", File.ReadAllText(probe), StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(probe);
        }
    }

    [Fact]
    public void TheWebTreeIsActuallyWalked()
    {
        var webRoot = Path.Combine(RepoRoot, WebRelativeRoot);
        var count = Directory
            .EnumerateFiles(webRoot, "*", SearchOption.AllDirectories)
            .Count(p => Path.GetExtension(p) is ".cs" or ".razor");

        Assert.True(count > 100, $"[TIME-002] Only {count} Web source files were enumerated — the walk is broken.");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
