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
    // #3056 — RegisterPage's entry is gone with its stylesheet. RegisterPage.razor renders NO markup at
    // all (it redirects to /account/sign-in?mode=register), so this was asserting a touch target on a
    // link that has not existed on any screen since #1518. The register surface IS covered: its links
    // are the shared <AuthDock> keys guarded above.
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
    [InlineData("Errors/ServerErrorPage.razor.css")]
    public void ErrorPageAction_MeetsTouchTarget(string css)
    {
        var content = Read(css);
        var rule = ExtractRuleBlock(content, ".error-btn");
        Assert.Contains("min-height: 44px", rule);
        Assert.DoesNotContain("min-height: 38px", content);
    }

    [Theory]
    // #2888 — feed-first IA has no dashboard: the 404/500 action must land on the feed home, never
    // the retired /admin/schedule route (redirects/gates for non-hosts and anon), and must not carry
    // the retired "dashboard" vocabulary (GoToDashboard → GoToFeed).
    [InlineData("Errors/ServerErrorPage.razor", "ServerError.GoToFeed")]
    public void ErrorPageAction_LandsOnFeed_NotRetiredDashboard(string razor, string localizationKey)
    {
        var content = Read(razor);
        Assert.Contains("href=\"/me/feed\"", content);
        Assert.DoesNotContain("/admin/schedule", content);
        Assert.Contains(localizationKey, content);
        Assert.DoesNotContain("GoToDashboard", content);
    }

    [Theory]
    // D32-E1 (DEC-292) — the 404 board's two actions are «Знайти заняття» (the catalogue) and «На головну»;
    // both must meet the 44px touch target, and neither may point at the retired /admin/schedule.
    [InlineData(".nf-primary")]
    [InlineData(".nf-secondary")]
    public void NotFoundAction_MeetsTouchTarget(string selector)
    {
        var rule = ExtractRuleBlock(Read("Errors/NotFoundPage.razor.css"), selector);
        Assert.True(rule.Contains("min-height: 44px") || rule.Contains("min-height: 56px"), selector);
        Assert.DoesNotContain("/admin/schedule", Read("Errors/NotFoundPage.razor"));
    }

    [Fact]
    // D32-E2 (DEC-292) — the 403's two actions are full-width pills; both must meet the 44px touch target.
    public void ForbiddenActions_MeetTouchTarget()
    {
        var css = Read("Errors/ForbiddenPage.razor.css");
        Assert.Contains(".fb-primary,\n.fb-secondary {", css);
        Assert.Contains("min-height: 56px", css);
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

    [Fact]
    // #3755 — `rem` resolves against HTML's font-size. `app.css` used to set `html, body { font-size:
    // var(--text-base) }` (14px), which silently rescaled every rem-sized value app-wide — including
    // canon's 44px touch targets — to 87.5% of its declared px (measured live at 38.5px). The token
    // belongs on `body` (default text size) only; `html`'s font-size must stay at the browser default
    // so rem-based sizing means what its literal px value says.
    public void RootFontSize_IsNotOverridden_SoRemStaysAt16px()
    {
        var appCss = File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/wwwroot/css/app.css"));

        var htmlRule = ExtractRuleBlock(appCss, "html, body");
        Assert.DoesNotContain("font-size", htmlRule);

        // ExtractRuleBlock's selector match isn't anchored to the start of a rule, so a plain "body"
        // lookup would match inside "html, body {" above instead of the standalone rule below it —
        // anchor to line start so it targets the body-only rule.
        var bodyOnlyMatch = Regex.Match(appCss, @"(?m)^body\s*\{(?<body>[^}]*)\}");
        Assert.True(bodyOnlyMatch.Success, "standalone 'body' CSS rule not found");
        Assert.Contains("font-size: var(--text-base)", bodyOnlyMatch.Groups["body"].Value);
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
