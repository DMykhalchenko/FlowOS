using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #602: the app serves a strict CSP (<c>style-src 'self'</c>),
/// which silently strips inline <c>&lt;style&gt;</c> blocks and <c>style="..."</c>
/// attributes in Blazor components — leaving every page unstyled. Component styling
/// must live in scoped <c>.razor.css</c> files (bundled into FlowOS.Web.styles.css,
/// served from origin and thus CSP-compliant). These tests fail if inline styling
/// is reintroduced into the Web component tree.
/// </summary>
public sealed class InlineStyleCspGuardTests
{
    private static readonly string ComponentsRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components");

    private static readonly Regex InlineStyleBlock =
        new(@"<style[\s>]", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Case-sensitive: a literal lowercase style="..." is authored markup that renders to a
    // DOM inline-style attribute (CSP-blocked). PascalCase Style="..." is a Blazor component
    // parameter (e.g. FlowButton Style="FlowButtonStyle.Secondary") resolved into a CSS class
    // server-side — it never becomes an inline style, so it must not trip this guard.
    private static readonly Regex InlineStyleAttribute =
        new(@"\sstyle\s*=\s*""", RegexOptions.Compiled);

    [Fact]
    public void RazorComponents_HaveNoInlineStyleBlocks()
    {
        var offenders = RazorFiles()
            .Where(file => InlineStyleBlock.IsMatch(File.ReadAllText(file)))
            .Select(ToRelative)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"Inline <style> blocks are stripped by CSP 'style-src self'. Move styles to a scoped .razor.css. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void RazorComponents_HaveNoInlineStyleAttributes()
    {
        var offenders = RazorFiles()
            .Where(file => InlineStyleAttribute.IsMatch(File.ReadAllText(file)))
            .Select(ToRelative)
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"Inline style=\"...\" attributes are stripped by CSP 'style-src self'. Use a scoped CSS class instead. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    private static IEnumerable<string> RazorFiles() =>
        Directory.EnumerateFiles(ComponentsRoot, "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    private static string ToRelative(string path) =>
        Path.GetRelativePath(FindRepoRoot(), path).Replace('\\', '/');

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
