using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #10730 (audit D52-N15, class К1): `--focus-ring` is the whole outline shorthand (`2px solid var(--sumi)`, D41-F1 / DEC-333). `outline: 2px solid var(--focus-ring)` therefore
// expands to `2px solid 2px solid …`, the declaration is dropped and the control draws NO ring. The way to use the token is `outline: var(--focus-ring)`.
public sealed partial class FocusRingTokenGuardTests
{
    [GeneratedRegex(@"outline\s*:\s*[^;}]*\b(solid|dashed|dotted)\b[^;}]*var\(--focus-ring\b")]
    private static partial Regex WidthAndStyleAroundTheToken();

    [Fact]
    public void NoStylesheetWrapsTheFocusRingTokenInAWidthAndStyleOfItsOwn()
    {
        var web = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");
        var offenders = Directory.EnumerateFiles(web, "*.css", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(f => WidthAndStyleAroundTheToken().IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(web, f))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "These stylesheets write `outline: <width> <style> var(--focus-ring…)`; the token already holds width, style and colour, so the declaration is invalid and draws no ring. "
            + "Write `outline: var(--focus-ring)`:\n  " + string.Join("\n  ", offenders));
    }

    [Fact]
    public void TheGuardSeesTheBrokenShape_SoItsSilenceMeansSomething()
    {
        Assert.Matches(WidthAndStyleAroundTheToken(), "a:focus-visible { outline: 2px solid var(--focus-ring); }");
        Assert.Matches(WidthAndStyleAroundTheToken(), "a:focus-visible { outline: 2px solid var(--focus-ring, currentColor); }");
        Assert.DoesNotMatch(WidthAndStyleAroundTheToken(), "a:focus-visible { outline: var(--focus-ring); outline-offset: 2px; }");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binaries.");
    }
}
