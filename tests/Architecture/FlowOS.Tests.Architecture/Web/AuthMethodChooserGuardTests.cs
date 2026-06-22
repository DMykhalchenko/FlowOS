namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #862 (epic #838 auth chooser), updated for the unified auth screen (#1518, TRC-UI-AUTH-001):
/// the single /account/sign-in screen offers login providers as "Continue with …" choices (no "Sign in
/// with X" action-verb repetition) and defers the social providers behind a bottom-sheet rather than
/// showing every method flat. RegisterPage.razor now only redirects to the unified screen, so the
/// markup guards target SignInPage.
/// </summary>
public sealed class AuthMethodChooserGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string SignIn = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor"));

    [Fact]
    public void SignIn_HasNoSignInWithProviderLabel()
    {
        Assert.DoesNotContain("Sign in with", SignIn);
    }

    [Fact]
    public void BothScreens_UseContinueWithProviders()
    {
        // Post-i18n (#1017): the labels moved into PublicResource. The unified screen references the
        // provider keys (so it offers Google + Facebook) and the EN resource keeps the "Continue with …"
        // wording — preserving the #862 intent (no "Sign in with X" action-verb repetition).
        // RegisterPage redirects to the unified screen (#1518), so only SignInPage carries the markup.
        Assert.Contains("ContinueWithGoogle", SignIn);
        Assert.Contains("ContinueWithFacebook", SignIn);

        var publicResx = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Resources", "Localization", "PublicResource.resx"));
        Assert.Contains("Continue with Google", publicResx);
        Assert.Contains("Continue with Facebook", publicResx);
    }

    [Fact]
    public void AuthScreen_DefersProvidersBehindSheet()
    {
        // #1518 (TRC-UI-AUTH-001) superseded #862's <details class="auth-email"> disclosure: the unified
        // screen keeps credentials as the primary form and defers the social providers into a bottom-sheet
        // revealed on demand, instead of showing every auth method flat. Guard the sheet's presence so a
        // regression to an always-flat provider list is caught.
        Assert.Contains("auth-sheet", SignIn);
    }

    // #940 DoD: OAuth icons retain their brand colors — not monochrome currentColor.
    // RegisterPage redirects to the unified screen (#1518); the OAuth icons live on SignInPage.
    [Theory]
    [InlineData("SignInPage.razor")]
    public void OAuthIcons_UseBrandColors_NotCurrentColor(string page)
    {
        var content = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", page));

        Assert.DoesNotContain("fill=\"currentColor\"", content);
        Assert.Contains("#4285F4", content); // Google blue
        Assert.Contains("#1877F2", content); // Facebook blue
    }

    // #940 DoD: auth inputs are ≥44px touch targets at ≥16px (no iOS focus auto-zoom).
    // The unified SignInPage (#1518) renders inputs via the shared FlowLineField component (.lf-input),
    // so its scoped CSS no longer defines .flow-field — these pages still use the legacy form fields.
    [Theory]
    [InlineData("RegisterPage.razor.css")]
    [InlineData("ForgotPasswordPage.razor.css")]
    [InlineData("ResetPasswordPage.razor.css")]
    public void AuthInputs_MeetTouchTargetAndFontSize(string css)
    {
        var rule = ExtractRuleBlock(File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", css)), ".flow-field");

        Assert.Contains("min-height: 44px", rule);
        Assert.Contains("font-size: 16px", rule);
    }

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = System.Text.RegularExpressions.Regex.Match(
            css, System.Text.RegularExpressions.Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
        Assert.True(match.Success, $"CSS rule '{selector}' not found");
        return match.Groups["body"].Value;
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
