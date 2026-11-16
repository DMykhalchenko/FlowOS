using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Docs;

/// <summary>
/// flowos-ops#1560 — a relative link in <c>docs/**</c> must point at something that exists.
///
/// The repository is open-core: a reader's first visit is often a link in a document, and a dead path there
/// is a page that is simply not found. Nothing in the toolchain noticed one (markdownlint's MD051 checks
/// fragments inside the same file only), and the removal of a densely cross-referenced set of documents
/// (FlowOS#4873) was exactly the change that breaks such links in bulk. Measured when this guard was
/// written: 2958 internal links across 703 documents, none dead — so the guard starts green and fails only
/// on a link someone breaks.
///
/// Scope on purpose: file or directory existence of a RELATIVE target. Not external URLs (a dead external
/// link is cosmetic and a network call has no place in a build gate), not fragments, and not site-absolute
/// targets such as <c>/classes/kyiv</c>, which are routes of the running app (guide pages link to them),
/// not paths in this repository. Fenced code and inline code are skipped: a link shown as an example is not
/// a link.
///
/// Known limits, none present in docs today: a target containing a parenthesis (<c>foo(1).md</c>) is cut
/// at the first <c>)</c> and would read as dead, and reference-style definitions (<c>[x]: path</c>) are not
/// scanned. Either would show up as a false "dead" or a missed link, not as a silent pass of a real one
/// the guard claims to cover.
/// </summary>
public sealed partial class DocsInternalLinkGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [GeneratedRegex(@"```.*?```|~~~.*?~~~", RegexOptions.Singleline)]
    private static partial Regex FencedCode();

    [GeneratedRegex(@"`[^`\n]*`")]
    private static partial Regex InlineCode();

    // An inline link, not an image: `[text](target "title")`. The target stops at whitespace or the
    // closing parenthesis; a `<...>`-wrapped target is skipped below.
    [GeneratedRegex(@"(?<!!)\[[^\]\n]*\]\(([^)\s]+)(?:\s+""[^""]*"")?\)")]
    private static partial Regex InlineLink();

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:")]
    private static partial Regex HasScheme();

    [Fact]
    public void EveryRelativeLinkInDocs_PointsAtSomethingThatExists()
    {
        var dead = new List<string>();

        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepoRoot, "docs"), "*.md", SearchOption.AllDirectories))
        {
            dead.AddRange(DeadLinks(File.ReadAllText(file), Path.GetDirectoryName(file)!)
                .Select(target => $"{Path.GetRelativePath(RepoRoot, file)} -> {target}"));
        }

        Assert.True(dead.Count == 0,
            "A relative link in docs/** points at a path that does not exist. Fix the link, or restore what it points at:"
            + Environment.NewLine + string.Join(Environment.NewLine, dead.Order()));
    }

    // The control: the guard can say "dead" at all. Without it a green run proves the regex matched
    // nothing, which is what an unreadable file or a changed link syntax would also produce.
    [Fact]
    public void ADeadRelativeLink_IsReported_AndTheOthersAreNot()
    {
        var text = string.Join(Environment.NewLine,
            "[gone](./no-such-file-xyz.md)",
            "[here](DocsInternalLinkGuardTests.cs)",
            "[dir](.)",
            "[anchor-only](#section)",
            "[site route](/classes/kyiv)",
            "[external](https://example.com/x)",
            "[mail](mailto:a@b.c)",
            "[fragment kept off](DocsInternalLinkGuardTests.cs#top)",
            "`[in code](./missing-in-code.md)`",
            "```",
            "[fenced](./missing-in-fence.md)",
            "```");

        var dead = DeadLinks(text, Path.Combine(RepoRoot, "tests", "Architecture", "FlowOS.Tests.Architecture", "Docs"));

        Assert.Equal(["./no-such-file-xyz.md"], dead);
    }

    private static List<string> DeadLinks(string markdown, string baseDirectory)
    {
        var text = InlineCode().Replace(FencedCode().Replace(markdown, string.Empty), string.Empty);
        var dead = new List<string>();

        foreach (Match match in InlineLink().Matches(text))
        {
            var target = match.Groups[1].Value;
            if (target.StartsWith('#') || target.StartsWith('<') || target.StartsWith('/') || HasScheme().IsMatch(target))
                continue;

            var path = Uri.UnescapeDataString(target.Split('#')[0].Split('?')[0]);
            if (path.Length == 0)
                continue;

            var full = Path.GetFullPath(Path.Combine(baseDirectory, path));
            if (!File.Exists(full) && !Directory.Exists(full))
                dead.Add(target);
        }

        return dead;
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
