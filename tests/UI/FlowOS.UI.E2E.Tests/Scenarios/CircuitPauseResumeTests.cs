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

        var modalClass = await page.EvaluateAsync<string>(
            "() => document.getElementById('components-reconnect-modal')?.className ?? ''");

        Assert.DoesNotContain("components-reconnect-rejected", modalClass);
        Assert.DoesNotContain("components-reconnect-failed", modalClass);
    }
}
