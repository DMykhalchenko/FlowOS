namespace FlowOS.Tests.Architecture.Web;

// Guard for #9705: the boards Actual, ActualStudent, ActualDone and DeskActual draw nothing under the
// last row of the feed — the calendar is the dock key «Календар» — so the old «в календар» terminus
// must not come back.
public sealed class FeedTerminusGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private const string FeedPage = "src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor";

    [Fact]
    public void FeedPage_RendersNoTerminusUnderTheList()
    {
        Assert.DoesNotContain("FlowFeedTerminus", Read(FeedPage));
    }

    [Fact]
    public void FeedPage_HasNoEndOfFeedAssist()
    {
        // The feed is finite: the terminus is the tail, so no assist is rendered in end-of-feed mode.
        Assert.DoesNotContain("IsEndOfFeed=\"true\"", Read(FeedPage));
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot, relative));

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
