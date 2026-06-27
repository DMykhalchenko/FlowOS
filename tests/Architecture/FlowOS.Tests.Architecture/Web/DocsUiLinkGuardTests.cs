using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Doc-lint guard: every relative Markdown link inside <c>docs/ui</c> must resolve to a
/// file that exists. The docs were consolidated into folders (canon / contracts / pages /
/// blueprints / _drafts), and a move that leaves a dangling link is exactly the
/// docs-drift this whole structure exists to prevent. External (http), anchor-only
/// (<c>#...</c>) and mailto links are ignored.
/// </summary>
public sealed class DocsUiLinkGuardTests
{
    private static readonly string DocsUi = Path.Combine(FindRepoRoot(), "docs", "ui");

    private static readonly Regex MdLink =
        new(@"\[[^\]]*\]\(([^)]+)\)", RegexOptions.Compiled);

    [Fact]
    public void EveryRelativeLinkInDocsUi_Resolves()
    {
        if (!Directory.Exists(DocsUi))
            return;

        var broken = new List<string>();
        foreach (var md in Directory.EnumerateFiles(DocsUi, "*.md", SearchOption.AllDirectories))
        {
            var dir = Path.GetDirectoryName(md)!;
            foreach (Match m in MdLink.Matches(File.ReadAllText(md)))
            {
                var target = m.Groups[1].Value.Trim();
                if (target.Length == 0
                    || target.StartsWith("http://") || target.StartsWith("https://")
                    || target.StartsWith("#") || target.StartsWith("mailto:"))
                    continue;

                var path = target.Split('#')[0];
                if (path.Length == 0 || path.EndsWith("/"))
                    continue;

                var resolved = Path.GetFullPath(Path.Combine(dir, path));
                if (!File.Exists(resolved) && !Directory.Exists(resolved))
                    broken.Add($"{Path.GetRelativePath(FindRepoRoot(), md).Replace('\\', '/')} -> `{target}`");
            }
        }

        Assert.True(
            broken.Count == 0,
            $"Broken relative links in docs/ui (a doc move left a dangling reference):"
            + $"{Environment.NewLine}{string.Join(Environment.NewLine, broken)}");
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
