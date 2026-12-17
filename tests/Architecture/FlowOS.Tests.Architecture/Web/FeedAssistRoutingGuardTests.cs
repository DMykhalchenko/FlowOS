namespace FlowOS.Tests.Architecture.Web;

// Guard for #1782 (component-canon §6a): FeedPage must hold no role→assist mapping of its own — the
// IFeedAssistProvider is the single source of assist content and routing. FeedPage may resolve keys
// and build the presentational FeedAssistCardView, but must not construct assist sets/cards or carry
// assist destination routes inline; those live in RoleBasedFeedAssistProvider.
public sealed class FeedAssistRoutingGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private const string FeedPage = "src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor";
    private const string Provider = "src/Web/FlowOS.Web/Feed/RoleBasedFeedAssistProvider.cs";

    [Fact]
    public void FeedPage_DelegatesToAssistProvider()
    {
        var feed = Read(FeedPage);

        Assert.Contains("IFeedAssistProvider", feed);
        Assert.Contains("EmptyAssistActions", feed);   // D52-K9: the provider's cards are page actions, FlowFeedAssist is retired
        Assert.Contains("AssistProvider.GetAssist", feed);
    }

    [Fact]
    public void FeedPage_DoesNotConstructAssistMapping()
    {
        var feed = Read(FeedPage);

        Assert.DoesNotContain("new FeedAssistSet(", feed);
        Assert.DoesNotContain("new FeedAssistCard(", feed);
    }

    [Fact]
    // Regression: the onboarding barrel must key off true feed emptiness, and the finite tail must be
    // suppressed while a search filter is active — never off the search-filtered view, which would
    // show onboarding/tail content over a non-matching search (a misleading dead end). End-of-feed is
    // terminus-only (#1955): there is no end-of-feed assist, and the terminus is search-suppressed.
    public void FeedPage_AssistGatesOnTrueEmptiness_NotSearchFiltered()
    {
        var feed = Read(FeedPage);

        // The core invariant is "_items.Count == 0" (true emptiness), not "Visible.Count == 0" (the
        // search-filtered view) — checked as a substring so #2326's added "&& _active?.Role !=
        // FeedRole.Payments" exclusion (Payments needs its «Записати» trigger reachable even when
        // truly empty, so it renders its own self-contained empty state instead) doesn't break this
        // guard; the exclusion only narrows which groups take this branch, it doesn't change what the
        // branch gates on.
        Assert.Contains("else if (_items.Count == 0", feed);
        // The feed is finite: no end-of-feed assist is resolved, and the terminus tail is gated on !Searching.
        Assert.DoesNotContain("FeedAssistContext.EndOfFeed", feed);
        Assert.Contains("!Searching", feed);
    }

    [Theory]
    // Assist-only destinations — they must be owned by the provider, never inlined in the page.
    // (/activate + /practitioner/profile retired with the role-expansion/setup cards — #1955/#1886.)
    [InlineData("/discover")]
    [InlineData("/practitioners")]
    [InlineData("/practitioner/find-space")]
    [InlineData("/admin/practitioners")]
    public void FeedPage_CarriesNoAssistRoutes(string route)
    {
        Assert.DoesNotContain(route, Read(FeedPage));
    }

    [Theory]
    [InlineData("/practitioners")]
    public void Provider_OwnsAssistRoutes(string route)
    {
        Assert.Contains(route, Read(Provider));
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
