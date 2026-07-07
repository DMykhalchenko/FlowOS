using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// Guard for #996 (epic #505 archetype): interactive elements on the auth/system pages must meet the
// 44px touch-target minimum. The E2E TouchTargetTests enforce this at runtime; this asserts the
// committed scoped CSS so the regression is caught without a browser.
public sealed class SystemPageTouchTargetGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private const string Pages = "src/Web/FlowOS.Web/Components/Pages";

    [Theory]
    // Unified auth (#1518, TRC-UI-AUTH-001): the old in-page text links were replaced by dock-plate
    // keys. The shared <AuthDock> keys (.adk) are now global (app.css) — guarded separately below.
    // The state/footer back links that remain on each page are guarded here.
    [InlineData("Account/RegisterPage.razor.css", ".register-link")]
    [InlineData("Account/ForgotPasswordPage.razor.css", ".forgot-link")]
    [InlineData("Account/ResetPasswordPage.razor.css", ".reset-link")]
    public void AuthTextLinks_MeetTouchTarget(string css, string selector)
    {
        var rule = ExtractRuleBlock(Read(css), selector);
        Assert.Contains("min-height: 44px", rule);
    }

    [Fact]
    // The shared AuthDock keys (sign-in/forgot/reset/sign-out) must meet the 44px touch target.
    public void AuthDockKeys_MeetTouchTarget()
    {
        var appCss = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/wwwroot/css/app.css"));
        var rule = ExtractRuleBlock(appCss, ".auth-dock .adk");
        Assert.Contains("min-height: 44px", rule);
    }

    [Theory]
    [InlineData("Errors/ForbiddenPage.razor.css")]
    [InlineData("Errors/NotFoundPage.razor.css")]
    [InlineData("Errors/ServerErrorPage.razor.css")]
    public void ErrorPageAction_MeetsTouchTarget(string css)
    {
        var content = Read(css);
        var rule = ExtractRuleBlock(content, ".error-btn");
        Assert.Contains("min-height: 44px", rule);
        Assert.DoesNotContain("min-height: 38px", content);
    }

    [Fact]
    // #1782 — assist barrel cards (FlowFeedAssist) are the action planes of the empty / end-of-feed
    // state; each must meet the 44px touch target.
    public void AssistRow_MeetsTouchTarget()
    {
        // Assist actions are AssistRows now (the barrel is retired, #2137) — the shared action row
        // must meet the 44px touch target.
        var css = File.ReadAllText(Path.Combine(
            RepoRoot, "src/Web/FlowOS.Web/Components/Shared/AssistRow.razor.css"));
        var rule = ExtractRuleBlock(css, ".asr");
        Assert.Contains("min-height: 44px", rule);
    }

    [Fact]
    // #1784 — the «в календар» feed terminus (FlowFeedTerminus) is a tappable jump to the calendar;
    // it must meet the 44px touch target.
    public void FeedTerminus_MeetsTouchTarget()
    {
        var css = File.ReadAllText(Path.Combine(
            RepoRoot, "src/Web/FlowOS.Web/Components/Shared/FlowFeedTerminus.razor.css"));
        var rule = ExtractRuleBlock(css, ".ft-cap");
        Assert.Contains("min-height: 44px", rule);
    }

    private static string Read(string relative) =>
        File.ReadAllText(Path.Combine(RepoRoot, Pages, relative));

    private static string ExtractRuleBlock(string css, string selector)
    {
        var match = Regex.Match(css, @"(?<![\w.\-])" + Regex.Escape(selector) + @"\s*\{(?<body>[^}]*)\}");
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
