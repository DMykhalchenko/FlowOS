namespace FlowOS.Tests.Architecture.Web;

// Guard for #1784 (component-canon §6a): the «в календар» terminus is the feed's last element. The
// end-of-feed assist card sits directly above it; nothing renders below the terminus.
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
    public void FeedPage_Terminus_FollowsEndOfFeedAssist_AsLastElement()
    {
        var feed = Read(FeedPage);

        var assistIdx = feed.IndexOf("IsEndOfFeed=\"true\"", StringComparison.Ordinal);
        var terminusIdx = feed.IndexOf("<FlowFeedTerminus", StringComparison.Ordinal);

        Assert.True(assistIdx >= 0, "end-of-feed assist must be present");
        Assert.True(terminusIdx > assistIdx, "the «в календар» terminus must follow the end-of-feed assist");

        // Nothing feed-bearing below the terminus: no FlowCard/FlowFeedAssist after it.
        var tail = feed[terminusIdx..];
        Assert.DoesNotContain("<FlowCard", tail);
        Assert.DoesNotContain("<FlowFeedAssist", tail);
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
