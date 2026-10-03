namespace FlowOS.UI.E2E.Tests.Scenarios;

// #6475 — mitigation for #6474: a frozen (backgrounded) tab killed the live _blazor WebSocket and,
// with nothing pausing the circuit first, unfreezing silently booted a fresh circuit instead of
// resuming the old one, discarding in-progress UI state. circuit-pause-resume.js now wires the
// Page Lifecycle freeze/resume events to Blazor's own pauseCircuit()/resumeCircuit() (traced in
// docs/architecture/security.md § Session & circuit lifetime → Mitigation). This drives the SAME
// Page.setWebLifecycleState CDP transition #6474 used to reproduce the bug, so a regression here
// (the wiring silently removed, or broken by a future blazor.web.js API change) is caught the same
// way the bug itself was found — not by asserting the internal circuit id, which nothing here reads,
// but by asserting the app's own pauseCircuit/resumeCircuit hooks actually fire around the freeze.
[Trait("Category", "RequiresE2E")]
public sealed class CircuitPauseResumeTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public CircuitPauseResumeTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableFact]
    public async Task PageLifecycleFreeze_CallsPauseCircuit_AndResumeCallsResumeCircuit()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        // Spy on the framework's own pause/resume entry points rather than reading internal circuit
        // state — this is exactly the pair circuit-pause-resume.js is required to call.
        await page.EvaluateAsync(@"() => {
            window.__flowosPauseCalls = 0;
            window.__flowosResumeCalls = 0;
            const originalPause = window.Blazor.pauseCircuit.bind(window.Blazor);
            const originalResume = window.Blazor.resumeCircuit.bind(window.Blazor);
            window.Blazor.pauseCircuit = (...args) => { window.__flowosPauseCalls++; return originalPause(...args); };
            window.Blazor.resumeCircuit = (...args) => { window.__flowosResumeCalls++; return originalResume(...args); };
        }");

        var cdp = await context.NewCDPSessionAsync(page);

        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "frozen" });
        await page.WaitForTimeoutAsync(250);
        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "active" });
        await page.WaitForTimeoutAsync(250);

        var pauseCalls = await page.EvaluateAsync<int>("() => window.__flowosPauseCalls");
        var resumeCalls = await page.EvaluateAsync<int>("() => window.__flowosResumeCalls");

        Assert.True(pauseCalls >= 1, "Blazor.pauseCircuit() was not called on the Page Lifecycle 'freeze' event");
        Assert.True(resumeCalls >= 1, "Blazor.resumeCircuit() was not called on the Page Lifecycle 'resume' event");
    }

    [SkippableFact]
    public async Task PageLifecycleFreeze_NeverShowsTheRejectedOrFailedReconnectState()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        var cdp = await context.NewCDPSessionAsync(page);

        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "frozen" });
        await page.WaitForTimeoutAsync(250);
        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "active" });

        // Give the resume round trip a moment, then confirm the modal never landed on the two
        // states that mean "the user must act" — a graceful pause/resume never should.
        await page.WaitForTimeoutAsync(3000);

        // The restore loop's worst case (4 attempts + settle) is ~20 s; wait on the outcome, not a clock.
        await page.WaitForFunctionAsync(
            "() => !(document.getElementById('components-reconnect-modal')?.className ?? '').includes('components-reconnect-paused')",
            null,
            new PageWaitForFunctionOptions { Timeout = 25000 });

        var modalClass = await page.EvaluateAsync<string>(
            "() => document.getElementById('components-reconnect-modal')?.className ?? ''");

        Assert.DoesNotContain("components-reconnect-rejected", modalClass);
        Assert.DoesNotContain("components-reconnect-failed", modalClass);
        // #6932 — `paused` renders nothing, so a circuit that never came back looked exactly like a
        // healthy page. After the settle window the modal must have left `paused` (back up, or
        // reloaded into a fresh circuit); staying in it means the page is dead and silent.
        Assert.DoesNotContain("components-reconnect-paused", modalClass);
    }

    private const string RejectedStateScript = @"() => document.getElementById('components-reconnect-modal')
        .dispatchEvent(new CustomEvent('components-reconnect-state-changed', { detail: { state: 'rejected' } }))";

    // #6622 — the terminal `rejected` state on a screen with no user-edited input must recover by
    // itself. The framework's own event is dispatched on the modal, exactly as blazor.web.js does.
    [SkippableFact]
    public async Task RejectedCircuit_OnACleanScreen_ReloadsThePageWithoutATap()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.EvaluateAsync("() => { window.__flowosBeforeReload = true; }");

        await page.EvaluateAsync(RejectedStateScript);
        await page.WaitForFunctionAsync("() => window.__flowosBeforeReload !== true", null, new() { Timeout = 5000 });
    }

    // #6622 — a screen the user has typed into keeps the warning: reloading would discard their input.
    [SkippableFact]
    public async Task RejectedCircuit_WithTypedInput_KeepsTheWarningAndDoesNotReload()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await page.EvaluateAsync(@"() => {
            window.__flowosBeforeReload = true;
            const field = document.createElement('input');
            field.id = 'flowos-e2e-dirty-field';
            document.body.prepend(field);
        }");
        await page.FocusAsync("#flowos-e2e-dirty-field");
        await page.Keyboard.TypeAsync("unsaved");

        await page.EvaluateAsync(RejectedStateScript);
        await page.WaitForTimeoutAsync(1500);

        Assert.True(await page.EvaluateAsync<bool>("() => window.__flowosBeforeReload === true"),
            "the page reloaded although the user had typed unsaved input");
    }
}
