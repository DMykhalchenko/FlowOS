using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Help;

/// <summary>Finds docs/help/articles and reads the articles with the page's own parser.</summary>
public static class HelpArticleFiles
{
    public static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AGENTS.md")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repository root (AGENTS.md) not found above the test binaries");
    }

    public static IReadOnlyList<HelpArticle> ReadAll(string? onlySlug = null) =>
        [.. Directory.GetFiles(Path.Combine(RepositoryRoot(), "docs", "help", "articles"), "*.md")
            .Order(StringComparer.Ordinal)
            .Select(f => HelpArticleParser.Parse(File.ReadAllText(f)))
            .Where(a => onlySlug is null || a.Slug == onlySlug)];
}
