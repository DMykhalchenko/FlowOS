using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// Guard for the ListRow board (#8757): FlowCard is one flat row of one height at every width. The row height is
// the board's 56px; the avatar slot is the board's 34px; there is no second height set per breakpoint.
public sealed class FlowCardSizingGuardTests
{
    private static readonly string Css = File.ReadAllText(
        Path.Combine(FindRepoRoot(), "src/Web/FlowOS.Web/Components/Shared/FlowCard.razor.css"));

    [Fact]
    public void RowHeight_IsTheBoardsFiftySix_AndNoOldAbsoluteSurvives()
    {
        Assert.Contains("min-height: 56px", Css);

        // The old leaks were the 72px/80px rows and the 48px avatar.
        Assert.DoesNotMatch(new Regex(@"min-height:\s*(72|80)px"), Css);
        Assert.DoesNotMatch(new Regex(@"(width|height):\s*48px"), Css);
    }

    [Fact]
    public void RowHeight_IsNotRetunedByABreakpoint()
    {
        Assert.DoesNotContain("min-width: 640px", Css);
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
