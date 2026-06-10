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
        Assert.Contains("Continue with Google", SignIn);
        Assert.Contains("Continue with Facebook", SignIn);
        Assert.Contains("Continue with Google", Register);
        Assert.Contains("Continue with Facebook", Register);
    }

    [Fact]
    public void BothScreens_HideCredentialFieldsBehindDetailsDisclosure()
    {
        Assert.Contains("<details class=\"auth-email\">", SignIn);
        Assert.Contains("<details class=\"auth-email\">", Register);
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
