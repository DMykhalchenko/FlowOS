using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// F-36 (#8250), owner's condition of 2026-10-21: a component stylesheet names a font through the TOKEN
/// (<c>var(--sans)</c>, <c>var(--display)</c>, <c>var(--num)</c>) and never spells a family out. The old
/// <c>var(--sans, 'Zen Kaku Gothic New', …)</c> fallbacks were dead — the tokens are always defined — and they
/// are exactly what kept the retired families alive in 40 files after the switch to Golos Text and Cormorant
/// Garamond. The families are still declared, once, in <c>wwwroot/css/radzen-theme.css</c>; that file is the
/// only place allowed to name them.
/// </summary>
public sealed partial class ZenFamilyLiteralGuardTests
{
    [GeneratedRegex(@"Zen\s+(Old\s+Mincho|Kaku\s+Gothic)", RegexOptions.IgnoreCase)]
    private static partial Regex ZenFamily();

    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string WebRoot = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web");

    [Fact]
    public void ComponentStylesheets_NameNoZenFamily()
    {
        var offenders = Directory.EnumerateFiles(Path.Combine(WebRoot, "Components"), "*.css", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select((line, index) => (file, line, number: index + 1)))
            .Where(x => ZenFamily().IsMatch(x.line))
            .Select(x => $"{Path.GetRelativePath(RepoRoot, x.file).Replace('\\', '/')}:{x.number}")
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "A component stylesheet spells out a retired Zen family. Use the token (var(--sans) / var(--display) / var(--num)); "
            + $"the families are declared in radzen-theme.css only. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
    }

    [Fact]
    public void TheGuard_CanSayYes()
    {
        // The control. Every assertion above is "nothing is wrong" and would pass just as quietly against a
        // mistyped path or a broken pattern. The pattern must match the exact shape that was removed, and the
        // one file that is ALLOWED to name the families must still be found naming them.
        Assert.Matches(ZenFamily(), "font-family: var(--sans, 'Zen Kaku Gothic New', system-ui, sans-serif);");
        Assert.Matches(ZenFamily(), "font-family: 'Zen Old Mincho', serif;");
        Assert.DoesNotMatch(ZenFamily(), "font-family: var(--sans);");

        var theme = File.ReadAllText(Path.Combine(WebRoot, "..", "FlowOS.Web.UI", "wwwroot", "css", "radzen-theme.css"));
        Assert.Matches(ZenFamily(), theme);

        Assert.True(
            Directory.EnumerateFiles(Path.Combine(WebRoot, "Components"), "*.css", SearchOption.AllDirectories).Count() > 100,
            "The guard is looking at too few component stylesheets — the path is wrong, and the test above passes on an empty set.");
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
