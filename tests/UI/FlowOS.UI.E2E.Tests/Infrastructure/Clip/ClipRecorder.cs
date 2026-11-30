// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using FlowOS.UI.E2E.Tests.Infrastructure.Help;

namespace FlowOS.UI.E2E.Tests.Infrastructure.Clip;

/// <summary>Who the take signs in as and which data it shows: the account of the catalogue state, the session minted for it through the signed door, the generation and the build the stand ran.</summary>
public sealed record ClipSession(string Email, System.Net.Cookie Cookie, string Generation, string Build);

/// <summary>
/// Records one take (#11802): a scripted pass over a stand, written as JPEG frames dated by their arrival plus <c>timeline.json</c>. It replaces the measurement HelpClipRecordingTests made of the help clips (#10139) and the temporary
/// recorder a consumer outside the repository used; what that consumer reads is <see cref="ClipTimeline"/>. A take talks to the stand's own host only (<see cref="ClipHostGuard"/>) and fails when a frame is not viewport times scale
/// (<see cref="ClipFrameSize"/>).
/// </summary>
public sealed class ClipRecorder(PlaywrightFixture browser, ClipFormat format, ClipScenario scenario, string outputRoot)
{
    private const int TypeDelayMs = 70;
    private const int SettleAfterActionMs = 500;
    private const int ElementWaitMs = 5_000;
    private const int OptionalElementWaitMs = 2_000;

    public string TakeDirectory { get; } = Path.Combine(outputRoot, $"{scenario.Name}-{format.Name}");

    public async Task<ClipTimeline> RecordAsync(ClipSession session)
    {
        var framesDirectory = Path.Combine(TakeDirectory, "frames");
        if (Directory.Exists(framesDirectory))
            Directory.Delete(framesDirectory, recursive: true);
        Directory.CreateDirectory(framesDirectory);

        var viewport = new ClipViewport(format.Width, format.Height, format.Scale);
        await using var context = await AuthHelper.NewStandSessionContextAsync(browser, BrowserProfile.DesktopWide, session.Email, Theme.Light, options =>
        {
            options.ViewportSize = new() { Width = format.Width, Height = format.Height };
            options.DeviceScaleFactor = (float)format.Scale;
            options.IsMobile = format.IsPhone;
            options.HasTouch = format.IsPhone;
            options.Locale = "uk-UA";
            options.TimezoneId = "Europe/Kyiv";
        }, session.Cookie);

        var blocked = new List<string>();
        await context.RouteAsync("**/*", route =>
        {
            if (ClipHostGuard.Allows(route.Request.Url, browser.BaseUrl))
                return route.FallbackAsync();

            lock (blocked)
                blocked.Add(new Uri(route.Request.Url).Host);
            return route.AbortAsync("blockedbyclient");
        });
        await BrowserProfiles.ApplyPublicSurfaceThemeAsync(context, browser.BaseUrl, Theme.Light);
        var page = await context.NewPageAsync();

        var frames = new List<ClipFrame>();
        var sizes = new List<(int Width, int Height)?>();
        var writes = new List<Task>();
        var clock = Stopwatch.StartNew();

        await page.Screencast.StartAsync(new()
        {
            Quality = 100,
            Size = new() { Width = format.FrameWidth, Height = format.FrameHeight },
            OnFrame = frame =>
            {
                // The Timestamp the callback carries was the same for every frame of a run (measured 2026-11-11), so a frame is dated by when it ARRIVED, on this take's clock.
                var arrived = clock.Elapsed.TotalSeconds;
                lock (frames)
                {
                    var file = $"frames/{frames.Count + 1:D6}.jpg";
                    frames.Add(new ClipFrame(arrived, file));
                    sizes.Add(JpegSize.Read(frame.Data));
                    writes.Add(File.WriteAllBytesAsync(Path.Combine(TakeDirectory, file), frame.Data));
                }

                return Task.CompletedTask;
            },
        });

        await page.GotoAsync($"{browser.BaseUrl.TrimEnd('/')}{scenario.Route}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var pageReady = clock.Elapsed.TotalSeconds;

        var steps = new List<ClipStepSpan>();
        var events = new List<ClipEvent>();
        foreach (var step in scenario.Steps)
        {
            var from = clock.Elapsed.TotalSeconds;
            foreach (var action in step.Actions)
                await RunAsync(page, action, step.Id, clock, viewport, events);
            steps.Add(new ClipStepSpan(step.Id, from, clock.Elapsed.TotalSeconds));
        }

        var duration = clock.Elapsed.TotalSeconds;
        await page.Screencast.StopAsync();
        Task[] pending;
        lock (frames)
            pending = [.. writes];
        await Task.WhenAll(pending);

        lock (blocked)
            Console.WriteLine($"clip: requests to other hosts not sent: {blocked.Count}{(blocked.Count == 0 ? string.Empty : $" ({string.Join(", ", blocked.Distinct())})")}");

        ClipFrameSize.Verify(format, sizes);

        var timeline = new ClipTimeline(
            Path.GetFileName(TakeDirectory),
            viewport,
            duration,
            pageReady,
            new ClipDataState(scenario.State, session.Generation),
            browser.BaseUrl,
            session.Build,
            frames,
            steps,
            events);
        await ClipTimelineWriter.WriteAsync(TakeDirectory, timeline);
        return timeline;
    }

    private static async Task RunAsync(IPage page, ClipAction action, string step, Stopwatch clock, ClipViewport viewport, List<ClipEvent> events)
    {
        var started = clock.Elapsed.TotalSeconds;
        ClipRect? rect = null;
        string kind;

        switch (action.Kind)
        {
            case ClipActionKind.Click:
                {
                    kind = "click";
                    var control = Visible(page, action.Target!);
                    if (!await AppearsAsync(control, action.Optional))
                    {
                        if (action.Optional)
                            return;
                        throw new InvalidOperationException($"clip.control_missing: step '{step}': the control to press ({action.Target}) is not there");
                    }

                    rect = await RectAsync(control, viewport);
                    await control.ClickAsync();
                    break;
                }

            case ClipActionKind.Fill:
                {
                    kind = "fill";
                    var field = Visible(page, action.Target!);
                    if (!await AppearsAsync(field, optional: false))
                        throw new InvalidOperationException($"clip.control_missing: step '{step}': the field to fill ({action.Target}) is not there");

                    rect = await RectAsync(field, viewport);
                    await field.ClickAsync();
                    await field.PressSequentiallyAsync(action.Text!, new() { Delay = TypeDelayMs });
                    break;
                }

            case ClipActionKind.Key:
                kind = "key";
                await page.Keyboard.PressAsync(action.Target!);
                break;

            case ClipActionKind.Scroll when action.Target is not null:
                {
                    kind = "scroll";
                    var element = Visible(page, action.Target);
                    if (!await AppearsAsync(element, optional: false))
                        throw new InvalidOperationException($"clip.control_missing: step '{step}': the element to scroll to ({action.Target}) is not there");

                    await element.ScrollIntoViewIfNeededAsync();
                    rect = await RectAsync(element, viewport);
                    break;
                }

            case ClipActionKind.Scroll:
                kind = "scroll";
                await page.Mouse.WheelAsync(0, action.Number!.Value);
                break;

            case ClipActionKind.Pause:
                await page.WaitForTimeoutAsync(action.Number!.Value);
                events.Add(new ClipEvent("pause", step, started, null));
                return;

            case ClipActionKind.Goto:
                kind = "goto";
                await page.GotoAsync($"{new Uri(page.Url).GetLeftPart(UriPartial.Authority)}{action.Target}");
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(action));
        }

        events.Add(new ClipEvent(kind, step, started, rect));
        await page.WaitForTimeoutAsync(SettleAfterActionMs);
    }

    private static ILocator Visible(IPage page, string selector) => page.Locator(selector).Locator("visible=true").First;

    private static async Task<ClipRect?> RectAsync(ILocator element, ClipViewport viewport) =>
        await element.BoundingBoxAsync() is { } box ? ClipRect.FromBox(box.X, box.Y, box.Width, box.Height, viewport) : null;

    // A control drawn by a Blazor Server round trip is not in the DOM the instant the previous click returns (#11452): wait for it as a person does, briefly for an optional one, longer for a required one.
    private static async Task<bool> AppearsAsync(ILocator control, bool optional)
    {
        try
        {
            await control.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = optional ? OptionalElementWaitMs : ElementWaitMs });
            return true;
        }
        catch (Exception ex) when (ex is PlaywrightException or TimeoutException)
        {
            return false;
        }
    }
}
