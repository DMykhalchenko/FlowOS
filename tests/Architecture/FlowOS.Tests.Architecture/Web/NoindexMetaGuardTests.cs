namespace FlowOS.Tests.Architecture.Web;

// #3825 — the noindex meta was previously emitted from LandingLayout via a `<HeadContent>` (#3783).
// It never actually reached a live page: Blazor's HeadOutlet keeps only the LAST `<HeadContent>`
// registered per render, and every public page under LandingLayout registers its own (og:title etc.),
// so the layout's registration was silently dropped on every single public page. `curl`'d staging
// HTML confirmed zero `meta[name=robots]` on 6/6 checked URLs while robots.txt correctly Disallow'd
// the same non-production environment. Fixed by emitting the meta directly from App.razor's own root
// `<head>`, which no descendant HeadContent can ever compete with. Source-level, not bUnit, because a
// component render of App.razor alone can't reproduce the collision that hid this for months — and
// the bUnit render that WAS in place (LandingLayout rendered without a competing page) is exactly the
// test-setup shape that let the original bug ship green.
public sealed class NoindexMetaGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static string Read(string relative) => File.ReadAllText(Path.Combine(RepoRoot, relative));

    [Fact]
    public void AppRazor_EmitsNoindexMetaByEnvironment()
    {
        var app = Read("src/Web/FlowOS.Web/Components/App.razor");

        Assert.Contains("HostEnvironment.IsProduction()", app);
        Assert.Contains("meta name=\"robots\" content=\"noindex, nofollow\"", app);
    }

    [Fact]
    public void LandingLayout_DoesNotOwnAnyHeadContent()
    {
        // A <HeadContent> re-added to LandingLayout (or any other Layout under App.razor's Routes
        // tree) would collide with every page's own HeadContent again — exactly this bug, again.
        var layout = Read("src/Web/FlowOS.Web.UI/Components/Layout/LandingLayout.razor");

        Assert.DoesNotContain("HeadContent", layout);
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
