namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Regression guard for #813, retargeted to the live surface: the social sign-in SVGs on
/// SignInPage's auth-sheet (<c>svg.auth-prov-ic</c>) declare only a viewBox, so without an explicit
/// size in CSS they stretch to fill the button (a giant provider logo). Superseded (#4255) the old
/// guard on app.css's now-deleted <c>.signin-google-icon</c>/<c>.signin-facebook-icon</c> rules —
/// those protected a selector nothing rendered; this one protects the rule the live markup actually
/// uses, defined in SignInPage.razor.css.
/// </summary>
public sealed class AuthProviderIconSizeGuardTests
{
    private static readonly string SignInPageCss = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor.css");

    [Fact]
    public void AuthProviderIcon_HasExplicitSizeConstraint()
    {
        var css = File.ReadAllText(SignInPageCss);

        var match = System.Text.RegularExpressions.Regex.Match(
            css, @"\.auth-prov-ic\s*\{(?<body>[^}]*)\}");

        Assert.True(match.Success, ".auth-prov-ic rule not found in SignInPage.razor.css");
        var body = match.Groups["body"].Value;

        Assert.True(
            body.Contains("width", StringComparison.OrdinalIgnoreCase)
                && body.Contains("height", StringComparison.OrdinalIgnoreCase),
            ".auth-prov-ic must declare an explicit width and height in SignInPage.razor.css so the " +
            "social-login SVG cannot stretch to fill the button (#813).");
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
