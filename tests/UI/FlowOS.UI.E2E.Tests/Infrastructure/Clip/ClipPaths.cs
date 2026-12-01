// SPDX-License-Identifier: Apache-2.0
using FlowOS.UI.E2E.Tests.Infrastructure.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>Where a take reads and writes: both a scenario file and the output folder live OUTSIDE the repository, so no scenario text, caption or produced media can be committed by accident.</summary>
public static class ClipPaths
{
    public static string RequireOutside(string path, string repositoryRoot, string what)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetFullPath(repositoryRoot).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return (full + Path.DirectorySeparatorChar).StartsWith(root, StringComparison.Ordinal)
            ? throw new InvalidOperationException($"clip.inside_repository: the {what} '{full}' is inside the repository — keep it outside")
            : full;
    }

    /// <summary>A help article's slug, or a path to a scenario file outside the repository.</summary>
    public static ClipScenario Load(string articleOrPath)
    {
        var isPath = articleOrPath.Contains('/') || articleOrPath.Contains('\\') || articleOrPath.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || File.Exists(articleOrPath);
        if (!isPath)
        {
            var article = HelpArticleFiles.ReadAll(articleOrPath).SingleOrDefault()
                ?? throw new FileNotFoundException($"clip.no_article: no help article '{articleOrPath}'");
            return ClipScenario.FromArticle(article);
        }

        var path = RequireOutside(articleOrPath, HelpArticleFiles.RepositoryRoot(), "scenario file");
        return ClipScenarioParser.Parse(File.ReadAllText(path), Path.GetFileNameWithoutExtension(path).ToLowerInvariant());
    }
}
