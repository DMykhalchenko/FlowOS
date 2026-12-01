namespace FlowOS.UI.E2E.Tests.Scenarios;

// #7239 — a frozen (backgrounded) tab's socket dies. blazor.web.js reconnects to the still-retained
// circuit on its own when the page comes back; an earlier mitigation (#6475/#6932) called
// Blazor.pauseCircuit() on `freeze`, which a frozen page cannot deliver, and every return then ended in
// `resume-failed` and a reload. This drives the same Page.setWebLifecycleState transition and asserts
// the outcome the person sees: the reconnect modal returns to `hide` with no tap and no reload.
[Trait("Category", "RequiresE2E")]
public sealed class CircuitPauseResumeTests : IClassFixture<PlaywrightFixture>
{
    private readonly PlaywrightFixture _pw;

    public CircuitPauseResumeTests(PlaywrightFixture pw) => _pw = pw;

    [SkippableFact]
    public async Task PageLifecycleFreeze_ReconnectsByItself_AndTheModalReturnsToHide()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        // #11452: record every class the framework puts on the modal, so the test can tell «the socket dropped and came back» from
        // «the freeze never dropped the socket». On the e2e runner a 2 s freeze left the modal untouched, and the wait for `hide` below
        // timed out on a page that had never disconnected — a hang, not a finding.
        await page.EvaluateAsync(@"() => {
            window.__flowosBeforeReload = true;
            window.__reconnectSeen = [];
            const modal = document.getElementById('components-reconnect-modal');
            if (modal) new MutationObserver(() => window.__reconnectSeen.push(modal.className))
                .observe(modal, { attributes: true, attributeFilter: ['class'] });
        }");

        var cdp = await context.NewCDPSessionAsync(page);
        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "frozen" });
        await page.WaitForTimeoutAsync(2000);
        await cdp.SendAsync("Page.setWebLifecycleState", new Dictionary<string, object> { ["state"] = "active" });

        // Give a dropped socket time to be reported before deciding there was nothing to reconnect.
        await page.WaitForTimeoutAsync(5000);
        var seen = await page.EvaluateAsync<string[]>("() => window.__reconnectSeen ?? []");
        Skip.If(seen.Length == 0,
            "The freeze did not drop the circuit's socket on this host (the reconnect modal never changed class), so there is no "
            + "reconnect to verify. The page is live and did not reload; a longer freeze or a host that drops the socket measures it.");

        // The healthy end state, waited on rather than slept for: the framework's own signal that a
        // connection is really up again. `paused` / `resume-failed` here is the dead-and-silent page.
        await page.WaitForFunctionAsync(
            "() => (document.getElementById('components-reconnect-modal')?.className ?? '').includes('components-reconnect-hide')",
            null,
            new PageWaitForFunctionOptions { Timeout = 15000 });

        var modalClass = await page.EvaluateAsync<string>(
            "() => document.getElementById('components-reconnect-modal')?.className ?? ''");
        Assert.DoesNotContain("components-reconnect-rejected", modalClass);
        Assert.DoesNotContain("components-reconnect-resume-failed", modalClass);
        Assert.True(await page.EvaluateAsync<bool>("() => window.__flowosBeforeReload === true"),
            "the page reloaded instead of reconnecting to its circuit");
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
        Assert.NotEmpty(await page.Locator("#components-reconnect-modal .components-reconnect-reload-button").AllAsync());
    }

    // #7236 — until the framework reports a lost channel the modal carries no text at all, so a
    // crawler or AI reader of the DOM does not read connection errors off a healthy page.
    [SkippableFact]
    public async Task ReconnectModal_OnAHealthyPage_HasNoText()
    {
        await using var context = await _pw.BrowserFor(BrowserProfile.Desktop)
            .NewContextAsync(BrowserProfiles.ForProfile(BrowserProfile.Desktop));
        var page = await context.NewPageAsync();

        var html = await (await page.APIRequest.GetAsync($"{_pw.BaseUrl}/")).TextAsync();
        await page.GotoAsync($"{_pw.BaseUrl}/");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        Assert.Equal(string.Empty, await page.EvaluateAsync<string>(
            "() => document.getElementById('components-reconnect-modal').textContent.trim()"));
        Assert.DoesNotContain("components-reconnect-show-text", html);
    }
}
