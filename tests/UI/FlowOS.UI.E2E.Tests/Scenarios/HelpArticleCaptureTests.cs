using FlowOS.UI.E2E.Tests.Infrastructure.Help;
using FlowOS.Web.Help;

namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// The help centre's screenshots (D52-H3, #9893) — taken by walking each article's steps on the stand, not drawn. For every article, every step, at 390 and 1440 px, in the light and the dark theme: open the step's page,
/// press the step's <c>click</c> control if it has one, find the step's <c>selector</c>, measure the element, photograph the square around it, and record the element's rectangle IN THAT PICTURE in the manifest.
///
/// A step whose selector is not on its page is a FINDING, not a skipped picture: the page changed and the article did not (spec.md → «The pictures»). The run collects every finding, still writes what it could take, and fails once at the end naming each.
/// A step whose page the stand or its edge answered with an error is not a finding: it is waited for, and what still fails is listed apart, as the stand being unavailable (<see cref="StandOutage"/>).
///
/// Environment: FLOWOS_E2E_BASE_URL (the stand), FLOWOS_HELP_HOST_STATE / FLOWOS_HELP_STUDENT_STATE (catalogue states, default host-first-day / student-payments; FLOWOS_HELP_RESET=0 skips the reset to a new generation, FLOWOS_HELP_STAND names the stand, default staging),
/// FLOWOS_E2E_EMAIL / FLOWOS_E2E_PASSWORD only to override the states with a person of a stand that has no catalogue, FLOWOS_E2E_BUILD_SHA (the commit the stand runs — the staleness check measures from it),
/// FLOWOS_HELP_SHOTS_DIR (default: src/Web/FlowOS.Web/wwwroot/help/shots), FLOWOS_HELP_ARTICLE (limit the run to one slug), FLOWOS_E2E_CHROMIUM_PATH (a Chromium already on the host).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class HelpArticleCaptureTests : IClassFixture<PlaywrightFixture>
{
    private const int Scale = 2;

    private static readonly (int Width, int Height)[] Viewports = [(390, 844), (1440, 900)];
    private static readonly Theme[] Themes = [Theme.Light, Theme.Dark];

    private readonly PlaywrightFixture _pw;
    private readonly StandOutage _outage = new(Task.Delay);

    // The status of the last document the page was answered with: a press that navigates can be answered by an error page too.
    private int _lastDocumentStatus;

    public HelpArticleCaptureTests(PlaywrightFixture pw) => _pw = pw;

    [Fact]
    public async Task EveryStepOfEveryArticle_IsPhotographed_OrIsAFinding()
    {
        // The person and the data come from the stand catalogue: the states are taken, reset to a new generation, and each is signed in as through the stand's signed door.
        // FLOWOS_E2E_EMAIL / _PASSWORD remain only as an explicit override for a stand that has no catalogue (a local run).
        var useStates = !E2ECredentials.ArePresent;
        await using var stand = new StandStates(Environment.GetEnvironmentVariable("FLOWOS_HELP_STAND") ?? "staging");

        var shotsDir = Environment.GetEnvironmentVariable("FLOWOS_HELP_SHOTS_DIR")
            ?? Path.Combine(HelpArticleFiles.RepositoryRoot(), "src", "Web", "FlowOS.Web", "wwwroot", "help", "shots");
        var articles = HelpArticleFiles.ReadAll(Environment.GetEnvironmentVariable("FLOWOS_HELP_ARTICLE"));
        Assert.SkipWhen(articles.Count == 0, "no article to photograph");

        var reset = Environment.GetEnvironmentVariable("FLOWOS_HELP_RESET") != "0";
        if (!useStates)
            E2ECredentials.RequireOrSkip();

        var taken = new List<HelpShot>();
        var findings = new List<string>();
        var outages = new List<string>();
        var window = Environment.GetEnvironmentVariable("FLOWOS_HELP_WINDOW") ?? HelpCaptureWindow.Label(DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime));

        // One state at a time: an agent holds at most two, and a state is released as soon as its articles are done. With states, an article is walked on the state its front matter names (`state:`), else on the default of its role;
        // without them (the explicit override), the person is the suite's own, one group per role.
        foreach (var group in articles.GroupBy(a => useStates ? HelpArticleStates.StateOf(a) + "|" + string.Join(",", a.Overlays ?? []) : (a.Role == HelpRole.Learning ? "learning" : "teaching")))
        {
            var role = group.First().Role;
            var stateName = group.Key.Split('|')[0];
            var email = useStates ? await stand.PrepareAsync(stateName, reset, student: role == HelpRole.Learning) : null;
            if (useStates)
            {
                foreach (var overlay in group.First().Overlays ?? [])
                    await stand.OverlayAsync(overlay, reset);
            }


            // One session for the whole group: the four contexts below share it (a mint is a request to the stand's edge).
            var cookie = email is null ? null : await StandStates.SessionCookieAsync(_pw.BaseUrl, email);

            foreach (var (width, height) in Viewports)
            {
                foreach (var theme in Themes)
                {
                    await using var context = await NewContextAsync(width, height, theme, role, email, cookie);
                    var page = await context.NewPageAsync();
                    page.Response += (_, response) =>
                    {
                        if (response.Request.IsNavigationRequest && response.Frame == page.MainFrame)
                            _lastDocumentStatus = response.Status;
                    };

                    foreach (var article in group)
                    {
                        foreach (var step in article.Steps)
                        {
                            var result = await PhotographWithRetryAsync(page, article, step, width, height, theme, shotsDir);
                            if (result.Shot is not null)
                                taken.Add(result.Shot);
                            else if (result.Outage is not null)
                                outages.Add(result.Outage);
                            else
                                findings.Add(result.Finding!);
                        }
                    }
                }
            }

            // After every group: a run that stops at a later one keeps the pictures it has taken on the record.
            HelpManifestWriter.Write(shotsDir, HelpManifestWriter.Merge(
                HelpManifestWriter.Read(shotsDir),
                window,
                Environment.GetEnvironmentVariable("FLOWOS_E2E_BUILD_SHA"),
                TimeProvider.System.GetUtcNow(),
                taken));

            if (useStates)
                await stand.ReleaseAsync(stateName);
        }

        var report = new List<string>();
        if (findings.Count > 0)
            report.Add("the page changed and the article did not — these steps could not be photographed:\n" + string.Join("\n", findings));
        if (outages.Count > 0)
            report.Add("the stand was unavailable — these steps were not photographed, and say nothing about their articles:\n" + string.Join("\n", outages));
        Assert.True(report.Count == 0, string.Join("\n\n", report));
    }

    private sealed record StepResult(HelpShot? Shot = null, string? Finding = null, string? Outage = null);

    // A Blazor circuit draws a page's controls a moment after the network is idle, so «not there» is decided after a bounded wait for the element, not at the first look: a control that never appears within the wait is the
    // finding, one that is merely late is not (a single variant — one theme at one width — reporting what the others photographed was this). An optional action (`?click`) does not wait: it asks only «is it there now».
    private static async Task<bool> AppearsAsync(ILocator element, bool optional = false)
    {
        try
        {
            // An optional control is one a phone has and a desktop does not (or the reverse): it is looked for for a moment, not once, because the circuit draws the page's keys a beat after the network is idle — a key that is only late must not be read as one that is absent.
            await element.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = optional ? 2_000 : 5_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    // A list arrives over the circuit, not over a request «network idle» sees, and some draw no skeleton meanwhile: wait until the document stops changing (10 s at most).
    private static Task SettledAsync(IPage page) => page.EvaluateAsync(
        """
        () => new Promise(resolve => {
            const done = () => { observer.disconnect(); clearTimeout(quiet); clearTimeout(cap); resolve(); };
            let quiet = setTimeout(done, 2000);
            const cap = setTimeout(done, 10000);
            const observer = new MutationObserver(() => { clearTimeout(quiet); quiet = setTimeout(done, 2000); });
            observer.observe(document.body, { childList: true, subtree: true, characterData: true });
        })
        """);

    // The pictures are shown to the users of production and live in a repository that will be public: a link the page builds from its own address must not name the stand.
    private static Task MaskStandHostAsync(IPage page, string standHost) => page.EvaluateAsync(
        """
        host => {
            const texts = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
            while (texts.nextNode()) {
                const node = texts.currentNode;
                if (node.nodeValue.includes(host)) node.nodeValue = node.nodeValue.replaceAll(host, 'flowos.in.ua');
            }
            for (const field of document.querySelectorAll('input, textarea')) {
                if (field.value.includes(host)) field.value = field.value.replaceAll(host, 'flowos.in.ua');
            }
        }
        """,
        standHost);

    private static async Task<bool> FinishedLoadingAsync(IPage page)
    {
        try
        {
            await page.Locator("[aria-busy='true']").Locator("visible=true").First.WaitForAsync(new() { State = WaitForSelectorState.Hidden, Timeout = 15_000 });
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
    }

    private async Task<IBrowserContext> NewContextAsync(int width, int height, Theme theme, HelpRole role, string? standEmail, System.Net.Cookie? sessionCookie = null)
    {
        // Chromium for both widths: the help pictures are the same screen at two widths, and Chromium is the engine every host here can launch.
        // A student's article is photographed as a student when FLOWOS_E2E_STUDENT_EMAIL / _PASSWORD are set (the host who teaches a class cannot book it); everything else as the suite's default person.
        var student = Environment.GetEnvironmentVariable("FLOWOS_E2E_STUDENT_EMAIL");
        var studentPassword = Environment.GetEnvironmentVariable("FLOWOS_E2E_STUDENT_PASSWORD");
        (string, string)? credentials = role == HelpRole.Learning && !string.IsNullOrWhiteSpace(student) && !string.IsNullOrWhiteSpace(studentPassword)
            ? (student, studentPassword)
            : null;

        void Configure(BrowserNewContextOptions options)
        {
            options.ViewportSize = new() { Width = width, Height = height };
            options.DeviceScaleFactor = Scale;
            options.IsMobile = width < 768;
            options.HasTouch = width < 768;
        }

        var context = standEmail is not null
            ? await AuthHelper.NewStandSessionContextAsync(_pw, BrowserProfile.DesktopWide, standEmail, theme, Configure, sessionCookie)
            : await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.DesktopWide, theme, Configure, credentials);

        await BrowserProfiles.ApplyPublicSurfaceThemeAsync(context, _pw.BaseUrl, theme);
        return context;
    }

    // A Blazor circuit re-renders a page under the locator («Element is not attached to the DOM»): the step is tried once more, and a second failure is a finding for that step, not an abort of the whole run.
    private async Task<StepResult> PhotographWithRetryAsync(IPage page, HelpArticle article, HelpStep step, int width, int height, Theme theme, string shotsDir)
    {
        try
        {
            // A step that misses its control is walked once more from the address: a control the page really lost misses twice, one the circuit drew late (seen at 390 in the dark theme, a different step on every run) does not. A finding is a step that fails twice.
            var first = await PhotographAsync(page, article, step, width, height, theme, shotsDir);
            return first.Finding is null ? first : await PhotographAsync(page, article, step, width, height, theme, shotsDir);
        }
        catch (PlaywrightException)
        {
            try
            {
                return await PhotographAsync(page, article, step, width, height, theme, shotsDir);
            }
            catch (PlaywrightException second)
            {
                return new(Finding: $"{article.Slug} step {step.Number} ({width}px, {theme}): the page changed under the locator twice — {second.Message.Split('\n')[0]}");
            }
        }
    }

    private async Task<StepResult> PhotographAsync(IPage page, HelpArticle article, HelpStep step, int width, int height, Theme theme, string shotsDir)
    {
        var label = $"{article.Slug} step {step.Number} ({width}px, {theme})";
        var path = ResolvePath(step.At ?? step.Route ?? article.Route, out var missingVariable);
        if (missingVariable is not null)
            return new(Finding: $"{label}: needs the environment variable {missingVariable} (a concrete value for {step.At})");

        var down = await _outage.OpenAsync(() => GotoAsync(page, $"{_pw.BaseUrl}{path}"));
        if (down is not null)
            return new(Outage: $"{label}: {down} on {path}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await SettledAsync(page);

        if (step.Do is not null)
        {
            var failed = await RunActionsAsync(page, step.Do);
            if (failed is not null)
                return Missed($"{label}: {failed} on {path}");
        }

        var target = page.Locator(step.Selector).Locator("visible=true").First;
        if (!await AppearsAsync(target))
        {
            // «Not on the page» and «on the page but not drawn» are different findings (a phone and a desktop draw a key in different places): say how many elements the DOM holds.
            var inDom = await page.Locator(step.Selector).CountAsync();
            if (Environment.GetEnvironmentVariable("FLOWOS_HELP_MISS_DIR") is { Length: > 0 } missDir)
            {
                Directory.CreateDirectory(missDir);
                await page.ScreenshotAsync(new() { Path = Path.Combine(missDir, $"{article.Slug}-{step.Number}-{width}-{theme}.png") });
            }

            return Missed($"{label}: selector {step.Selector} is not on {path} ({inDom} in the DOM, none visible)");
        }

        // The control can be drawn while the list beside it is still a skeleton: that picture is blank around the marker. A screen that never finishes loading is a finding.
        if (!await FinishedLoadingAsync(page))
            return Missed($"{label}: {path} is still loading (aria-busy) and was not photographed");

        await SettledAsync(page);
        await MaskStandHostAsync(page, new Uri(_pw.BaseUrl).Authority);
        await target.ScrollIntoViewIfNeededAsync();
        // A control under the fixed dock counts as visible, so it is not scrolled and the picture shows the dock over it.
        await target.EvaluateAsync(
            "e => { const r = e.getBoundingClientRect(); const hit = document.elementFromPoint(r.x + r.width / 2, r.y + r.height / 2); "
            + "if (!hit || !e.contains(hit)) e.scrollIntoView({ block: 'center', inline: 'nearest' }); }");
        var rect = await target.BoundingBoxAsync();
        if (rect is null)
            return Missed($"{label}: selector {step.Selector} has no box on {path}");

        var element = new Box(rect.X, rect.Y, rect.Width, rect.Height);
        var clip = HelpCaptureGeometry.ClipAround(element, width, height);
        var themeName = theme == Theme.Dark ? "dark" : "light";
        var file = $"{article.Slug}/{step.Number}-{width}-{themeName}.jpg";
        var full = Path.Combine(shotsDir, file);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);

        var scale = HelpCaptureGeometry.ScaleFor(clip, Scale);
        await page.ScreenshotAsync(new()
        {
            Path = full,
            Scale = scale == Scale ? ScreenshotScale.Device : ScreenshotScale.Css,
            Type = ScreenshotType.Jpeg,
            Quality = 82,
            // An entrance animation is not the screen: without this a panel is photographed in its first, empty frame.
            Animations = ScreenshotAnimations.Disabled,
            Clip = new() { X = (float)clip.X, Y = (float)clip.Y, Width = (float)clip.Width, Height = (float)clip.Height },
        });

        var shot = new HelpShot(article.Slug, step.Number, width, themeName, file, (int)(clip.Width * scale), (int)(clip.Height * scale), HelpCaptureGeometry.MarkerIn(element, clip, scale));
        return new(shot);
    }

    private StepResult Missed(string description) => StandOutage.IsErrorStatus(_lastDocumentStatus)
        ? new(Outage: $"{description} (HTTP {_lastDocumentStatus})")
        : new(Finding: description);

    // What answered instead of the page — an error status, the browser's network error, or nothing in time; null when the page is there.
    private static async Task<string?> GotoAsync(IPage page, string url)
    {
        try
        {
            var response = await page.GotoAsync(url);
            return response is not null && StandOutage.IsErrorStatus(response.Status) ? $"HTTP {response.Status}" : null;
        }
        catch (TimeoutException)
        {
            return "no answer in time";
        }
        catch (PlaywrightException error) when (error.Message.Contains("net::ERR_", StringComparison.Ordinal))
        {
            return error.Message.Split('\n')[0];
        }
    }

    // «{env:NAME}» in a path is a value the stand knows and the repository must not; «{stand:booking-link:LABEL}» is the personal booking link the stand derives from its own secret (StandBookingLink; FlowOS#11048),
    // for the booking a scenario names by label. Returns the name that is missing, if any.
    private static string ResolvePath(string path, out string? missing)
    {
        missing = null;
        var result = path;
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(path, @"\{env:(?<name>[A-Z0-9_]+)\}"))
        {
            var value = Environment.GetEnvironmentVariable(match.Groups["name"].Value);
            if (string.IsNullOrWhiteSpace(value))
                missing ??= match.Groups["name"].Value;
            else
                result = result.Replace(match.Value, value, StringComparison.Ordinal);
        }

        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(path, @"\{stand:booking-link:(?<label>[a-z0-9-]+)\}"))
        {
            var token = StandStates.BookingLinkToken(match.Groups["label"].Value);
            if (token is null)
                missing ??= "FLOWOS_STAND_SECRET";
            else
                result = result.Replace(match.Value, token, StringComparison.Ordinal);
        }

        return result;
    }

    // `click SEL` · `?click SEL` (only when a visible control is there) · `fill SEL = text` · `key NAME` (a key pressed on the page, e.g. Escape closes a sheet), separated by « ;; ». Returns a description of the action that could not be done, or null.
    private static async Task<string?> RunActionsAsync(IPage page, string actions)
    {
        foreach (var raw in actions.Split(" ;; ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var optional = raw.StartsWith('?');
            var action = optional ? raw[1..] : raw;

            if (action.StartsWith("click ", StringComparison.Ordinal))
            {
                var selector = action["click ".Length..];
                var control = page.Locator(selector).Locator("visible=true").First;
                if (!await AppearsAsync(control, optional))
                {
                    if (optional)
                        continue;
                    return $"the control to press ({selector}) is not there";
                }

                await control.ClickAsync();
            }
            else if (action.StartsWith("fill ", StringComparison.Ordinal))
            {
                var parts = action["fill ".Length..].Split(" = ", 2);
                var field = page.Locator(parts[0]).Locator("visible=true").First;
                if (parts.Length != 2 || !await AppearsAsync(field))
                    return $"the field to fill ({parts[0]}) is not there";
                await field.FillAsync(parts[1]);
            }
            else if (action.StartsWith("key ", StringComparison.Ordinal))
            {
                await page.Keyboard.PressAsync(action["key ".Length..]);
            }
            else
            {
                return $"an action this run does not know ({raw})";
            }

            await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
            await page.WaitForTimeoutAsync(1_000);
        }

        return null;
    }
}
