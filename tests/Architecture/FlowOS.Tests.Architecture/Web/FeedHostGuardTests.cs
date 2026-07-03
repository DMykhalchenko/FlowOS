namespace FlowOS.Tests.Architecture.Web;

// Guard for #1865 gap 3 (page-canon §7): the Стрічка feed host is the FeedPage drum (component-canon
// §6a), not a separate generic list component. The former FlowFeed<TItem> host — a flat day-grouped
// list with prev/next chevrons that implemented none of §6a and had zero production callers — was
// removed; this guard keeps that orphan from silently returning as a parallel, non-§6a feed host.
public sealed class FeedHostGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private const string DeadHost = "src/Web/FlowOS.Web/Components/Shared/FlowFeed.razor";
    private const string FeedPage = "src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor";
    private const string WebComponents = "src/Web/FlowOS.Web/Components";

    [Fact]
    public void GenericFlowFeedHost_IsRemoved()
    {
        Assert.False(
            File.Exists(Path.Combine(RepoRoot, DeadHost)),
            "The orphan FlowFeed<TItem> host must stay deleted (#1865): the feed host is the FeedPage drum.");
    }

    [Fact]
    public void NoProduction_Razor_InstantiatesAGenericFlowFeedHost()
    {
        var offenders = Directory
            .EnumerateFiles(Path.Combine(RepoRoot, WebComponents), "*.razor", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f) is var text
                && (text.Contains("<FlowFeed ", StringComparison.Ordinal)
                 || text.Contains("<FlowFeed>", StringComparison.Ordinal)
                 || text.Contains("FlowFeed<", StringComparison.Ordinal)))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "No component may instantiate a generic FlowFeed host (§6a — the drum is the host). Offenders: "
            + string.Join(", ", offenders));
    }

    [Fact]
    public void FeedPage_RemainsTheDrumHost()
    {
        var feed = File.ReadAllText(Path.Combine(RepoRoot, FeedPage));
        Assert.Contains("<FlowCard", feed);
        Assert.Contains("<FlowFeedTerminus", feed);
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
