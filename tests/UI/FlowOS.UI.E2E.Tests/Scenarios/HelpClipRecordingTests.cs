// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Security.Cryptography;
using FlowOS.UI.E2E.Tests.Infrastructure.Help;
using FlowOS.Web.Help;
using Xunit.Abstractions;

namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>
/// A MEASUREMENT of Playwright's screencast for the help clips (#10139, D52-H3): is a recording good enough for our screens. It records the article
/// <c>create-class</c> as ONE continuous pass per width — one <c>GotoAsync</c>, then only the delta of each step's <c>do</c> against the previous step's (the chains of
/// create-class are cumulative: step 4 is step 3 plus one click) — with the text typed letter by letter and a pause after each step, and prints the start and the end
/// of each step in the recording, the width of the frames, the distinct frames per sheet opening and the longest gap between two of them.
///
/// It judges none of those numbers: a criterion not met is the result. The one thing it asserts is that every frame is the viewport times the scale — that the page fills the picture (#11634; <see cref="ClipBrowserFixture"/>). The clips are written to FLOWOS_HELP_CLIPS_DIR (default: a folder under the
/// temp directory), are not committed and are not published. Does not touch <see cref="HelpArticleCaptureTests"/>.
///
/// Environment: FLOWOS_E2E_BASE_URL, FLOWOS_STAND_STAGING_URL (the person and data come from the article's catalogue state, as in HelpArticleCaptureTests; FLOWOS_E2E_EMAIL / FLOWOS_E2E_PASSWORD only override it), FLOWOS_E2E_CHROMIUM_PATH (a Chromium already on the host),
/// FLOWOS_HELP_CLIPS_DIR, FLOWOS_HELP_ARTICLE (default create-class).
/// </summary>
[Trait("Category", "RequiresE2E")]
public sealed class HelpClipRecordingTests : IClassFixture<ClipBrowserFixture>
{
    private const int Scale = ClipBrowserFixture.Scale;
    private const int PauseAfterStepMs = 1200;
    private const int TypeDelayMs = 70;
    private const int SheetSettleMs = 900;

    private static readonly (int Width, int Height)[] Viewports = [(390, 844), (1440, 900)];

    private readonly ClipBrowserFixture _pw;
    private readonly ITestOutputHelper _out;

    public HelpClipRecordingTests(ClipBrowserFixture pw, ITestOutputHelper output)
    {
        _pw = pw;
        _out = output;
    }

    [SkippableFact]
    public async Task CreateClass_IsRecordedAsOneContinuousPass_AtBothWidths()
    {
        var slug = Environment.GetEnvironmentVariable("FLOWOS_HELP_ARTICLE") ?? "create-class";
        var article = HelpArticleFiles.ReadAll(slug).SingleOrDefault();
        Skip.If(article is null, $"no article {slug}");

        var dir = Environment.GetEnvironmentVariable("FLOWOS_HELP_CLIPS_DIR") ?? Path.Combine(Path.GetTempPath(), "help-clips");
        Directory.CreateDirectory(dir);

        // The person and the data come from the stand catalogue, as in HelpArticleCaptureTests (FlowOS#11048, D11): the article's state is taken, reset to a new generation, its overlays laid on top, and the session
        // is minted through the signed door. FLOWOS_E2E_EMAIL / _PASSWORD remain only as an explicit override for a stand without a catalogue.
        await using var stand = new StandStates(Environment.GetEnvironmentVariable("FLOWOS_HELP_STAND") ?? "staging");
        string? email = null;
        System.Net.Cookie? cookie = null;
        if (E2ECredentials.ArePresent)
        {
            E2ECredentials.RequireOrSkip();
        }
        else
        {
            var reset = Environment.GetEnvironmentVariable("FLOWOS_HELP_RESET") != "0";
            var state = HelpArticleStates.StateOf(article!);
            email = await stand.PrepareAsync(state, reset, student: article!.Role == HelpRole.Learning);
            foreach (var overlay in article.Overlays ?? [])
                await stand.OverlayAsync(overlay, reset);
            cookie = await StandStates.SessionCookieAsync(_pw.BaseUrl, email);
        }

        foreach (var (width, height) in Viewports)
            await RecordAsync(article!, width, height, dir, email, cookie);
    }

    private async Task RecordAsync(HelpArticle article, int width, int height, string dir, string? standEmail, System.Net.Cookie? sessionCookie)
    {
        void Configure(BrowserNewContextOptions options)
        {
            options.ViewportSize = new() { Width = width, Height = height };
            options.DeviceScaleFactor = Scale;
            options.IsMobile = width < 768;
            options.HasTouch = width < 768;
        }

        await using var context = standEmail is not null
            ? await AuthHelper.NewStandSessionContextAsync(_pw, BrowserProfile.DesktopWide, standEmail, Theme.Light, Configure, sessionCookie)
            : await AuthHelper.NewAuthenticatedContextAsync(_pw, BrowserProfile.DesktopWide, Theme.Light, Configure);
        await BrowserProfiles.ApplyPublicSurfaceThemeAsync(context, _pw.BaseUrl, Theme.Light);
        var page = await context.NewPageAsync();

        var frames = new List<(double Timestamp, string Hash, int ViewportWidth, int Length)>();
        var file = Path.Combine(dir, $"{article.Slug}-{width}{(Environment.GetEnvironmentVariable("FLOWOS_HELP_NO_ACTIONS") == "1" ? "-plain" : string.Empty)}.webm");
        var sizes = new HashSet<(int Width, int Height)?>();
        var clock = Stopwatch.StartNew();

        await page.Screencast.StartAsync(new()
        {
            Path = file,
            Size = new() { Width = width * Scale, Height = height * Scale },
            OnFrame = frame =>
            {
                lock (frames)
                {
                    frames.Add((clock.Elapsed.TotalMilliseconds, Convert.ToHexString(SHA256.HashData(frame.Data)), frame.ViewportWidth, frame.Data.Length));
                    sizes.Add(JpegSize.Read(frame.Data));
                }

                return Task.CompletedTask;
            },
        });
        // FLOWOS_HELP_NO_ACTIONS=1 records without the pointer and the action label: they animate, so with them on every frame differs and «distinct frames» also counts the overlay.
        await using var actions = Environment.GetEnvironmentVariable("FLOWOS_HELP_NO_ACTIONS") == "1" ? null : await page.Screencast.ShowActionsAsync(new());

        await page.GotoAsync($"{_pw.BaseUrl}{article.Route}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.WaitForTimeoutAsync(PauseAfterStepMs);

        var done = new List<string>();
        var windows = new List<(string Label, double From, double To)>();
        foreach (var step in article.Steps)
        {
            var wanted = step.Do is null ? [] : SplitActions(step.Do);
            if (!wanted.Take(done.Count).SequenceEqual(done) || wanted.Count < done.Count)
            {
                _out.WriteLine($"{width}px step {step.Number}: its actions do not continue the previous step's — not a continuous pass, recorded from a fresh page is not done here");
                break;
            }

            var started = clock.ElapsedMilliseconds;
            foreach (var action in wanted.Skip(done.Count))
            {
                // The Timestamp the callback carries was the same for every frame of the run (measured 2026-11-11), so a frame is dated by when it ARRIVED, on this run's clock; a sheet opening is the span from just before the press to the end of the settle.
                var from = clock.Elapsed.TotalMilliseconds;
                await RunAsync(page, action);
                if (action.Contains(".op-sheet-trigger", StringComparison.Ordinal))
                {
                    await page.WaitForTimeoutAsync(SheetSettleMs);
                    var to = clock.Elapsed.TotalMilliseconds;
                    windows.Add(($"step {step.Number}: {action}", from, to));
                }
            }

            done = wanted;
            await page.WaitForTimeoutAsync(PauseAfterStepMs);
            _out.WriteLine($"{width}px step {step.Number} «{step.Title}»: from {started} ms to {clock.ElapsedMilliseconds} ms of the recording");
        }

        await page.Screencast.StopAsync();
        _out.WriteLine($"{width}px recording: {file}");

        Report(width, frames, windows);

        lock (frames)
        {
            _out.WriteLine($"{width}px frame size in pixels: {string.Join(", ", sizes)}");
            Assert.Equal([(width * Scale, height * Scale)], sizes);
        }
    }

    private void Report(int width, List<(double Timestamp, string Hash, int ViewportWidth, int Length)> frames, List<(string Label, double From, double To)> windows)
    {
        lock (frames)
        {
            _out.WriteLine($"{width}px frames delivered to OnFrame: {frames.Count}, distinct {frames.Select(f => f.Hash).Distinct().Count()}, viewport width {string.Join("/", frames.Select(f => f.ViewportWidth).Distinct())}");
            if (frames.Count > 0)
                _out.WriteLine($"{width}px first frame arrived at {frames[0].Timestamp:F0} ms of the run, last at {frames[^1].Timestamp:F0} ms; frame size min/max {frames.Min(f => f.Length)}/{frames.Max(f => f.Length)} bytes");
            foreach (var (label, from, to) in windows)
            {
                var inside = frames.Where(f => f.Timestamp >= from && f.Timestamp <= to).ToList();
                var gaps = inside.Zip(inside.Skip(1), (a, b) => b.Timestamp - a.Timestamp).ToList();
                _out.WriteLine($"{width}px sheet opening arrivals (ms after the press, * = a frame that differs from the one before): {string.Join(" ", inside.Select((f, i) => $"{f.Timestamp - from:F0}{(i > 0 && inside[i - 1].Hash != f.Hash ? "*" : string.Empty)}"))}");
                _out.WriteLine($"{width}px sheet opening ({label}): from {from - frames[0].Timestamp:F0} ms to {to - frames[0].Timestamp:F0} ms after the first frame; {inside.Count} frames in {to - from:F0} ms, {inside.Select(f => f.Hash).Distinct().Count()} distinct, longest gap {(gaps.Count == 0 ? 0 : gaps.Max()):F0} ms");
            }
        }
    }

    private static List<string> SplitActions(string actions) =>
        [.. actions.Split(" ;; ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    // The same grammar as HelpArticleCaptureTests (`click`, `?click`, `fill`, `key`), but a text is typed letter by letter and no action waits for the network idle — a clip shows what a person sees.
    private static async Task RunAsync(IPage page, string raw)
    {
        var optional = raw.StartsWith('?');
        var action = optional ? raw[1..] : raw;

        if (action.StartsWith("click ", StringComparison.Ordinal))
        {
            var control = page.Locator(action["click ".Length..]).Locator("visible=true").First;
            if (await AppearsAsync(control, optional))
                await control.ClickAsync();
            else
                Assert.True(optional, $"the control to press ({action}) is not there");
        }
        else if (action.StartsWith("fill ", StringComparison.Ordinal))
        {
            var parts = action["fill ".Length..].Split(" = ", 2);
            var field = page.Locator(parts[0]).Locator("visible=true").First;
            if (parts.Length != 2 || !await AppearsAsync(field, optional: false))
                Assert.Fail($"the field to fill ({parts[0]}) is not there — {await DescribeAsync(page, parts[0])}");
            await field.ClickAsync();
            await field.PressSequentiallyAsync(parts[1], new() { Delay = TypeDelayMs });
        }
        else if (action.StartsWith("key ", StringComparison.Ordinal))
        {
            await page.Keyboard.PressAsync(action["key ".Length..]);
        }
        else
        {
            Assert.Fail($"an action this run does not know ({raw})");
        }

        await page.WaitForTimeoutAsync(500);
    }

    // #11452: a control drawn by a Blazor Server round trip (an OptionPicker's sheet) is not in the DOM the instant the previous
    // click returns. Counting at once skipped every optional step that opens such a sheet, left the sheet open over the wizard,
    // and the next required field read as «not there». Wait for it as a person does — briefly for an optional step, longer for
    // a required one — then decide; a person's clip includes that wait.
    // #11452: «not there» alone could not tell a missing field from a hidden one or one under an open sheet, and the run keeps no
    // trace of this test. Say what the page holds for the selector, so the next red run names its own cause.
    private static async Task<string> DescribeAsync(IPage page, string selector)
    {
        try
        {
            return await page.EvaluateAsync<string>(@"sel => {
                const all = [...document.querySelectorAll(sel)];
                const boxes = all.map(e => {
                    const r = e.getBoundingClientRect(); const cs = getComputedStyle(e);
                    return `${Math.round(r.width)}x${Math.round(r.height)}@${Math.round(r.top)} display=${cs.display} visibility=${cs.visibility} hiddenAncestor=${!!e.closest('[hidden],[inert]')}`;
                });
                const sheets = document.querySelectorAll('.op-sheet, [role=dialog]').length;
                const visible = el => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0; };
                const fields = [...document.querySelectorAll('input[name], textarea[name], select[name]')].filter(visible).map(e => e.name).slice(0, 12);
                const heads = [...document.querySelectorAll('h1, h2, [aria-current=step], .wzd-step--current, .wzd-title')].filter(visible)
                    .map(e => e.textContent.trim().replace(/\s+/g, ' ').slice(0, 40)).slice(0, 6);
                return `${all.length} match(es) [${boxes.join('; ')}], open sheets/dialogs=${sheets}, url=${location.pathname}${location.search}, `
                    + `visible fields=[${fields.join(', ')}], headings=[${heads.join(' | ')}]`;
            }", selector) + await ScreenshotAsync(page);
        }
        catch (PlaywrightException ex)
        {
            return $"(could not describe: {ex.Message})";
        }
    }

    // The picture of the moment, beside the run's traces (`FLOWOS_E2E_TRACE_DIR`, uploaded by e2e.yml): a description says what the
    // DOM holds, a screenshot says what a person would have seen.
    private static async Task<string> ScreenshotAsync(IPage page)
    {
        var dir = Environment.GetEnvironmentVariable("FLOWOS_E2E_TRACE_DIR");
        if (string.IsNullOrWhiteSpace(dir)) return "";
        try
        {
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"helpclip-missing-{Guid.NewGuid():N}.png");
            await page.ScreenshotAsync(new() { Path = path, FullPage = true });
            return $", screenshot={Path.GetFileName(path)}";
        }
        catch (PlaywrightException)
        {
            return "";
        }
    }

    private static async Task<bool> AppearsAsync(ILocator control, bool optional)
    {
        try
        {
            await control.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = optional ? 2_000 : 5_000 });
            return true;
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            return false;
        }
    }
}
