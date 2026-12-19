using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7546 (DEC-299 item 4): the interface wordmark is the canonical `FlowWordmark` component everywhere. Audited 2026-11-24: no page draws the wordmark as text and none carries a second
// copy of its path (the e-mail letters use the PNG renditions in wwwroot/brand, which a mail client needs). This holds the audit: a later copy fails here instead of drifting.
public sealed class WordmarkSingleSourceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static IEnumerable<string> SourceFiles(params string[] extensions) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

    private static string Component => Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web.UI", "Components", "Shared", "FlowWordmark.razor");

    [Fact]
    public void TheWordmarkGeometry_LivesInTheComponentAlone_AndItIsDrawnInCurrentColour()
    {
        var component = File.ReadAllText(Component);
        var firstCoordinate = Regex.Match(component, @"<path fill=""currentColor"" d=""\s*(M[0-9.]+,[0-9.]+)").Groups[1].Value;
        Assert.NotEmpty(firstCoordinate);

        var copies = SourceFiles(".razor", ".cs", ".css", ".js", ".html", ".svg")
            .Where(f => !string.Equals(f, Component, StringComparison.OrdinalIgnoreCase))
            .Where(f => File.ReadAllText(f).Contains(firstCoordinate, StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToArray();
        Assert.True(copies.Length == 0, "a second copy of the wordmark path: " + string.Join(", ", copies));

        // Both themes: every path of the component is currentColor, never a literal.
        Assert.DoesNotMatch(@"<path[^>]*fill=""#", component);
        Assert.DoesNotMatch(@"<path[^>]*fill=""rgb", component);
    }

    [Fact]
    public void NoPage_DrawsTheWordmarkAsText()
    {
        // A text node that is just «flow» / «FlowOS» inside an element classed brand, logo or wordmark. (Eyebrow labels that say «FlowOS» are labels, not the mark.)
        var textWordmark = new Regex(@"<(?:span|div|a|p|h[1-6])[^>]*class=""[^""]*(?:brand|logo|wordmark)[^""]*""[^>]*>\s*(?:flow|FlowOS|flowOS)\s*</", RegexOptions.IgnoreCase);

        var offenders = SourceFiles(".razor")
            .Where(f => textWordmark.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(RepoRoot, f))
            .ToArray();
        Assert.True(offenders.Length == 0, "the wordmark drawn as text: " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheComponent_IsUsedWhereTheBoardsDrawTheMark_AndTheCountDoesNotFall()
    {
        // The layouts and the doors named by the issue all reach the mark through the component.
        var users = SourceFiles(".razor").Count(f => File.ReadAllText(f).Contains("<FlowWordmark", StringComparison.Ordinal));
        Assert.True(users >= 12, $"FlowWordmark is used in {users} files; it was 12 when audited");
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
