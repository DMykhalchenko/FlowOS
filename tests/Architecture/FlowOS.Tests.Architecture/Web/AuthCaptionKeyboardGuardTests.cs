using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #6724 — App.razor sets interactive-widget=resizes-content, so with the on-screen keyboard open the
// layout viewport shrinks and every bottom-anchored element rides up with it. The auth dock is pinned
// on purpose (it is the confirm key, and AccountLayout reserves its footprint as scroll padding); the
// consent caption is a SECOND fixed element with no reserve, and on a short viewport it was drawn on
// the phone field. Measured live: 360px wide, ?intent=teach, 320px tall → caption on the field.
//
// The guard holds both halves: the caption IS fixed by default (so the rule below is not vacuous — a
// refactor that made it static everywhere would retire the dock-adjacent layout), and a short-viewport
// media block takes it back into flow.
public sealed class AuthCaptionKeyboardGuardTests
{
    private static string SignInCss => File.ReadAllText(Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Components", "Pages", "Account", "SignInPage.razor.css"));

    [Fact]
    public void AuthFoot_IsFixedAboveTheDockByDefault()
    {
        var rule = Regex.Match(SignInCss, @"(?m)^\.auth-foot\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.False(string.IsNullOrWhiteSpace(rule), ".auth-foot base rule not found.");
        Assert.Matches(@"position\s*:\s*fixed", rule);
    }

    [Fact]
    public void AuthFoot_LeavesItsFixedSlot_OnAShortViewport()
    {
        var block = Regex.Match(
            SignInCss,
            @"@media\s*\(\s*max-height\s*:\s*\d+px\s*\)\s*\{\s*\.auth-foot\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.False(
            string.IsNullOrWhiteSpace(block),
            "SignInPage.razor.css must take .auth-foot out of fixed positioning in a (max-height: …) media "
            + "block — the keyboard-open viewport is short, and a fixed caption lands on the field (#6724).");
        Assert.Matches(@"position\s*:\s*static", block);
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
