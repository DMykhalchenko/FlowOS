// SPDX-License-Identifier: Apache-2.0
using FlowOS.UI.E2E.Tests.Infrastructure.Clip;
using FlowOS.UI.E2E.Tests.Infrastructure.Help;
using Xunit.Abstractions;

namespace FlowOS.UI.E2E.Tests.Scenarios;

/// <summary>The browser a take is recorded in: the scale is set on the browser itself, so each format has its own (<see cref="ClipFormat"/>).</summary>
public sealed class ReelBrowserFixture() : PlaywrightFixture([ClipFormat.Reel.ScaleFlag], launchWebKit: false);

public sealed class GuideBrowserFixture() : PlaywrightFixture([ClipFormat.Guide.ScaleFlag], launchWebKit: false);

/// <summary>
/// Records a take of a scenario on a stand (#11802): JPEG frames and <c>timeline.json</c> outside the repository. Run through <c>scripts/tooling/clip-record.ps1</c>, which sets the environment:
/// FLOWOS_CLIP_SCENARIO (a help article's slug, or a path to a scenario file outside the repository), FLOWOS_CLIP_OUT (a folder outside the repository), FLOWOS_E2E_BASE_URL (the stand, a local one too),
/// FLOWOS_CLIP_STAND (the catalogue's stand: staging | demo; default staging), FLOWOS_CLIP_BUILD (the commit the stand runs), FLOWOS_CLIP_RESET=0 (do not reset the state to a new generation), FLOWOS_E2E_CHROMIUM_PATH.
/// </summary>
public abstract class ClipTakeTests(PlaywrightFixture browser, ClipFormat format, ITestOutputHelper output)
{
    [SkippableFact]
    public async Task Take_IsRecordedOnTheStand()
    {
        var chosen = Environment.GetEnvironmentVariable("FLOWOS_CLIP_SCENARIO");
        var outRoot = Environment.GetEnvironmentVariable("FLOWOS_CLIP_OUT");
        Skip.If(string.IsNullOrWhiteSpace(chosen) || string.IsNullOrWhiteSpace(outRoot), "FLOWOS_CLIP_SCENARIO and FLOWOS_CLIP_OUT name the take; run it through scripts/tooling/clip-record.ps1");

        var scenario = ClipPaths.Load(chosen!);
        var outputRoot = ClipPaths.RequireOutside(outRoot!, HelpArticleFiles.RepositoryRoot(), "output folder");

        await using var stand = new StandStates(Environment.GetEnvironmentVariable("FLOWOS_CLIP_STAND") ?? "staging");
        var reset = Environment.GetEnvironmentVariable("FLOWOS_CLIP_RESET") != "0";
        var (email, generation) = await stand.PrepareWithGenerationAsync(scenario.State, reset, scenario.Student);
        foreach (var overlay in scenario.Overlays)
            await stand.OverlayAsync(overlay, reset);

        var cookie = await StandStates.SessionCookieAsync(browser.BaseUrl, email);
        var build = Environment.GetEnvironmentVariable("FLOWOS_CLIP_BUILD") is { Length: > 0 } commit ? commit : "unknown";

        var recorder = new ClipRecorder(browser, format, scenario, outputRoot);
        var timeline = await recorder.RecordAsync(new ClipSession(email, cookie, generation, build));
        output.WriteLine($"{format.Name}: {timeline.Frames.Count} frames, {timeline.Duration:F1} s, {timeline.Steps.Count} steps, {timeline.Events.Count} events — {recorder.TakeDirectory}");
    }
}

[Trait("Category", "RequiresE2E")]
public sealed class ReelTakeTests(ReelBrowserFixture browser, ITestOutputHelper output) : ClipTakeTests(browser, ClipFormat.Reel, output), IClassFixture<ReelBrowserFixture>;

[Trait("Category", "RequiresE2E")]
public sealed class GuideTakeTests(GuideBrowserFixture browser, ITestOutputHelper output) : ClipTakeTests(browser, ClipFormat.Guide, output), IClassFixture<GuideBrowserFixture>;
