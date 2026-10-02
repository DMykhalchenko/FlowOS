using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #6724 found that the consent caption, a SECOND fixed element beside the auth dock, was drawn on the phone
// field when the on-screen keyboard shrank the viewport. DEC-158 (#6913) removed the cause rather than guarding
// the symptom: the sign-in page renders no dock, its confirm key is in the form flow, and the caption is in flow
// after the content at every width. The guard now holds that contract so a fixed caption cannot come back.
public sealed class AuthCaptionKeyboardGuardTests
{
    private static string SignInCss => File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor.css"));

    private static string SignInRazor => File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor"));

    [Fact]
    public void AuthFoot_IsInFlow_AtEveryWidth()
    {
        var rule = Regex.Match(SignInCss, @"(?m)^\.auth-foot\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.False(string.IsNullOrWhiteSpace(rule), ".auth-foot base rule not found.");
        Assert.DoesNotMatch(@"position\s*:\s*(fixed|sticky)", rule);
        Assert.DoesNotMatch(@"(?m)^\s*\.auth-foot\s*\{[^}]*position\s*:\s*fixed", SignInCss);
    }

    [Fact]
    public void SignInPage_RendersNoDock_AndKeepsItsConfirmKeyInTheForm()
    {
        Assert.DoesNotContain("<AuthDock", SignInRazor);
        Assert.Contains("class=\"auth-submit\"", SignInRazor);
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

        throw new InvalidOperationException("Repository root (FlowOS.sln) not found.");
    }
}
