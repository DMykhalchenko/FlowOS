namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #862 (epic #838 auth chooser): the sign-in / register screens present login methods as a
/// single set of "Continue with …" choices and hide the credential fields behind a native &lt;details&gt;
/// disclosure. Regressing to "Sign in with X" labels or always-visible fields repeats the action verb
/// and shows the full form up front again.
/// </summary>
public sealed class AuthMethodChooserGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string SignIn = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor"));

    private static readonly string Register = File.ReadAllText(Path.Combine(
        RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "RegisterPage.razor"));

    [Fact]
    public void SignIn_HasNoSignInWithProviderLabel()
    {
        Assert.DoesNotContain("Sign in with", SignIn);
    }

    [Fact]
    public void BothScreens_UseContinueWithProviders()
    {
        // Post-i18n (#1017): the labels moved into PublicResource. The screens reference the provider
        // keys (so both still offer Google + Facebook) and the EN resource keeps the "Continue with …"
        // wording — preserving the #862 intent (no "Sign in with X" action-verb repetition).
        Assert.Contains("ContinueWithGoogle", SignIn);
        Assert.Contains("ContinueWithFacebook", SignIn);
        Assert.Contains("ContinueWithGoogle", Register);
        Assert.Contains("ContinueWithFacebook", Register);

        var publicResx = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Resources", "Localization", "PublicResource.resx"));
        Assert.Contains("Continue with Google", publicResx);
        Assert.Contains("Continue with Facebook", publicResx);
    }

    [Fact]
    public void BothScreens_HideCredentialFieldsBehindDetailsDisclosure()
    {
        // Match class without requiring the exact closing '>' — the element may carry additional
        // attributes (e.g. open="@expr") that do not change the architectural intent.
        Assert.Contains("<details class=\"auth-email\"", SignIn);
        Assert.Contains("<details class=\"auth-email\"", Register);
    }

    // #940 DoD: OAuth icons retain their brand colors — not monochrome currentColor.
    [Theory]
    [InlineData("SignInPage.razor")]
    [InlineData("RegisterPage.razor")]
    public void OAuthIcons_UseBrandColors_NotCurrentColor(string page)
    {
        var content = File.ReadAllText(Path.Combine(
            RepoRoot, "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", page));

        Assert.DoesNotContain("fill=\"currentColor\"", content);
        Assert.Contains("#4285F4", content); // Google blue
        Assert.Contains("#1877F2", content); // Facebook blue
    }

    // #940 DoD: auth inputs are ≥44px touch targets at ≥16px (no iOS focus auto-zoom).
    [Theory]
    [InlineData("SignInPage.razor.css")]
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
