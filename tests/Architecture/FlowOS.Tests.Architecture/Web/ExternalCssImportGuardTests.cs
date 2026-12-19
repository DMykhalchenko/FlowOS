using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #606: the app serves a strict CSP (<c>style-src 'self'</c>),
/// which blocks any stylesheet pulled from a third-party origin — including a CSS
/// <c>@import url('https://fonts.googleapis.com/...')</c>. The Washi brand fonts must
/// be self-hosted (woff2 under <c>wwwroot/fonts</c> + local <c>@font-face</c>), not
/// imported from Google. This test fails if an external stylesheet import is reintroduced.
/// </summary>
public sealed class ExternalCssImportGuardTests
{
    private static readonly string CssRoot =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web.UI", "wwwroot", "css");

    private static readonly Regex ExternalImport =
        new(@"@import\s+(?:url\()?\s*['""]?https?://", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [Fact]
    public void Stylesheets_HaveNoExternalImports()
    {
        var offenders = Directory.EnumerateFiles(CssRoot, "*.css", SearchOption.AllDirectories)
            .Where(file => ExternalImport.IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(FindRepoRoot(), file).Replace('\\', '/'))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            $"External @import is blocked by CSP 'style-src self'. Self-host the asset instead. Offenders:{Environment.NewLine}{string.Join(Environment.NewLine, offenders)}");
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
