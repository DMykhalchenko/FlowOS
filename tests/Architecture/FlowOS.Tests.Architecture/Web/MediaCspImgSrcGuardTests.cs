using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards ADR-0011 §3: media is served through-app from a private store, so the CSP
/// <c>img-src</c> directive must stay <c>'self'</c> (plus <c>data:</c>) — no public bucket,
/// CDN, or signed-URL origin may be allow-listed while serving is through-app. This keeps media
/// non-extractable (Constitution Article II). The test fails if <c>img-src</c> is broadened to
/// any remote origin (http/https/scheme-relative/wildcard).
/// </summary>
public sealed class MediaCspImgSrcGuardTests
{
    private static readonly string SecurityHeadersSource = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Middleware", "SecurityHeadersMiddleware.cs");

    [Fact]
    public void Csp_ImgSrc_StaysSelfOnly()
    {
        var source = File.ReadAllText(SecurityHeadersSource);

        // Comments are stripped before matching: this guard reads SOURCE TEXT, so it used to bind to the
        // first `img-src` anywhere in the file — including one inside a `//` comment explaining why the
        // directive stays closed. A comment about the rule then failed the rule, with a diff that looked
        // nothing like a CSP change (#3519). The directive is what is under guard, not the prose near it.
        var code = Regex.Replace(source, @"//.*$", string.Empty, RegexOptions.Multiline);

        var match = Regex.Match(code, @"img-src\s+([^;""]*)", RegexOptions.IgnoreCase);
        Assert.True(match.Success, "Could not locate the img-src directive in SecurityHeadersMiddleware.");

        var directive = match.Groups[1].Value.Trim();
        Assert.Equal("'self' data:", directive);

        Assert.DoesNotContain("http", directive, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("//", directive, StringComparison.Ordinal);
        Assert.DoesNotContain("*", directive, StringComparison.Ordinal);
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
