namespace FlowOS.Tests.Architecture.Web;

// Guard for #1784 / #1955 (component-canon §6a): the «в календар» terminus is the feed's last
// element — end-of-feed is terminus-only (the feed is finite), so nothing feed-bearing renders
// below the terminus.
public sealed class FeedTerminusGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private const string FeedPage = "src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor";

    [Fact]
    public void FeedPage_RendersTerminus()
    {
        Assert.Contains("<FlowFeedTerminus", Read(FeedPage));
    }

    [Fact]
    public void FeedPage_Terminus_IsTail_WithNothingFeedBearingAfter()
    {
        var feed = Read(FeedPage);

        var terminusIdx = feed.IndexOf("<FlowFeedTerminus", StringComparison.Ordinal);
        Assert.True(terminusIdx >= 0, "the «в календар» terminus must be present");

        // End-of-feed is terminus-only (#1955): nothing feed-bearing renders below the terminus —
        // no FlowCard, and no end-of-feed FlowFeedAssist tail after it.
        var tail = feed[terminusIdx..];
        Assert.DoesNotContain("<FlowCard", tail);
        Assert.DoesNotContain("<FlowFeedAssist", tail);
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
