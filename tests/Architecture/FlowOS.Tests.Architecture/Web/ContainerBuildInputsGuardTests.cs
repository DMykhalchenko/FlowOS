using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// Staging's container build copies ONLY what it names from docs/ (the build context is trimmed by .containerignore): a file the Web project embeds from docs/ that the Containerfile does not COPY
// fails the image build with CS1566 and no test sees it. It has happened four times (the Solar registry, the changelog, the help articles, the guides) and again with the link-card wordmark (#7545,
// staging 24.11). This holds the whole class: every docs/ file or folder FlowOS.Web.csproj embeds or links must be COPYed and re-included.
public sealed class ContainerBuildInputsGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static IEnumerable<string> DocsInputsOfTheWebProject()
    {
        var csproj = File.ReadAllText(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "FlowOS.Web.csproj"));
        foreach (Match m in Regex.Matches(csproj, @"Include=""((?:\.\.[\\/]){3}docs[\\/][^""]+)"""))
        {
            var path = m.Groups[1].Value.Replace('\\', '/');
            yield return path[path.IndexOf("docs/", StringComparison.Ordinal)..];
        }
    }

    // «docs/guides/*.md» → the folder «docs/guides»; a plain file stays itself.
    private static string Anchor(string path) => path.Contains('*') ? path[..path.LastIndexOf('/')] : path;

    [Fact]
    public void EveryDocsInputOfTheWebProject_IsCopiedByTheContainerfile_AndReIncludedByTheIgnoreFile()
    {
        var inputs = DocsInputsOfTheWebProject().ToArray();
        Assert.NotEmpty(inputs);

        var copied = File.ReadAllLines(Path.Combine(RepoRoot, "Containerfile"))
            .Select(l => l.Trim()).Where(l => l.StartsWith("COPY docs/", StringComparison.Ordinal))
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1].TrimEnd('/')).ToArray();
        var reIncluded = File.ReadAllLines(Path.Combine(RepoRoot, ".containerignore"))
            .Select(l => l.Trim()).Where(l => l.StartsWith("!docs/", StringComparison.Ordinal))
            .Select(l => Anchor(l[1..]).TrimEnd('/')).ToArray();

        foreach (var input in inputs)
        {
            var anchor = Anchor(input);
            bool Covers(string[] roots) => roots.Any(r => anchor == r || anchor.StartsWith(r + "/", StringComparison.Ordinal));
            Assert.True(Covers(copied), $"{input}: the Containerfile has no COPY for it — the staging image build will fail");
            Assert.True(Covers(reIncluded), $"{input}: .containerignore does not re-include it — the COPY would find nothing");
        }
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
