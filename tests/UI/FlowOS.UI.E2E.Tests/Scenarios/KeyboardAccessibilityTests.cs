namespace FlowOS.UI.E2E.Tests.Scenarios;

// DEC-333 item 7 (D41-K-T, #7619): axe and a keyboard pass over the booking, the payment and a sheet. The three are
// the guest booking sheet of a priced class — its payment-way choice (DEC-240) IS the payment a guest meets before
// the provider's own page — and the «Вже є акаунт?» sheet it opens (D41-F3: the focus goes in, stays in, and comes
// back to what opened it). The class is the demo-stand's (DemoBookableStandScenario: priced, topped up on every boot,
// so it cannot age out); FLOWOS_E2E_BOOKING_SLUG points the pass at another space.
[Trait("Category", "RequiresE2E")]
public sealed class KeyboardAccessibilityTests : IClassFixture<PlaywrightFixture>
{
    private const string DefaultSlug = "demo-stand";
    private const int MaxTabPresses = 120;

    // What a keyboard must reach: everything a mouse can act on. A disabled control and a hidden one are not actions.
    private const string ActionSelector =
        "a[href], button:not([disabled]), input:not([disabled]):not([type=\"hidden\"]), select:not([disabled]), "
        + "textarea:not([disabled]), [role=\"switch\"], [role=\"radio\"], [tabindex]:not([tabindex=\"-1\"])";

    private readonly PlaywrightFixture _pw;

    public KeyboardAccessibilityTests(PlaywrightFixture pw) => _pw = pw;

    private static string Slug =>
        Environment.GetEnvironmentVariable("FLOWOS_E2E_BOOKING_SLUG") is { Length: > 0 } slug ? slug : DefaultSlug;

    [SkippableTheory]
    [InlineData(Theme.Light)]
    [InlineData(Theme.Dark)]
    public async Task GuestBookingSheet_WithThePaymentChoice_HasNo_WcagCriticalOrSeriousViolations(Theme theme)
    {
        await using var context = await NewGuestContextAsync(theme);
        var page = await context.NewPageAsync();

        await OpenGuestBookingAsync(page);

        await AxeHelper.AssertNoWcagViolationsAsync(page);
    }

    [SkippableTheory]
    [InlineData(Theme.Light)]
    [InlineData(Theme.Dark)]
    public async Task SignInWaysSheet_Open_HasNo_WcagCriticalOrSeriousViolations(Theme theme)
    {
        await using var context = await NewGuestContextAsync(theme);
        var page = await context.NewPageAsync();
        await OpenGuestBookingAsync(page);

        await page.Locator(".bk-guest-signin-hint").ClickAsync();
        await Expect(page.Locator(".ws-sheet[role=\"dialog\"]")).ToBeVisibleAsync();

        await AxeHelper.AssertNoWcagViolationsAsync(page);
    }

    [SkippableFact]
    public async Task GuestBookingSheet_TheKeyboardReachesEveryAction()
    {
        await using var context = await NewGuestContextAsync(Theme.Light);
        var page = await context.NewPageAsync();
        await OpenGuestBookingAsync(page);

        var actions = await MarkActionsAsync(page, ".bk-sheet-page");
        Assert.True(actions.Count >= 6, $"the booking sheet drew only {actions.Count} actions — it did not open as a guest's");

        var reached = new HashSet<string>(StringComparer.Ordinal);
        await page.Locator("body").FocusAsync();
        for (var i = 0; i < MaxTabPresses && !reached.IsSupersetOf(actions.Keys); i++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await FocusedMarkAsync(page) is { } mark)
                reached.Add(mark);
        }

        var missed = actions.Where(a => !reached.Contains(a.Key)).Select(a => a.Value).ToArray();
        Assert.True(missed.Length == 0, $"Tab never reached: {string.Join(" · ", missed)}");
    }

    [SkippableFact]
    public async Task GuestBookingSheet_ThePaymentWayIsChosenFromTheKeyboard()
    {
        await using var context = await NewGuestContextAsync(Theme.Light);
        var page = await context.NewPageAsync();
        await OpenGuestBookingAsync(page);

        var ways = page.Locator(".bk-pay-ways [role=\"radio\"]");
        var count = await ways.CountAsync();
        Assert.True(count >= 2, $"the payment choice has {count} ways — nothing to choose between");

        // Each way in turn: reached by Tab alone, taken by Space, and the choice is the one announced (aria-checked).
        for (var target = count - 1; target >= 0; target--)
        {
            await TabUntilAsync(page, ways.Nth(target));
            await page.Keyboard.PressAsync("Space");
            await Expect(ways.Nth(target)).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(page.Locator(".bk-pay-ways [role=\"radio\"][aria-checked=\"true\"]")).ToHaveCountAsync(1);
        }
    }

    [SkippableFact]
    public async Task SignInWaysSheet_TheFocusGoesIn_StaysIn_AndComesBackOnEscape()
    {
        await using var context = await NewGuestContextAsync(Theme.Light);
        var page = await context.NewPageAsync();
        await OpenGuestBookingAsync(page);

        var opener = page.Locator(".bk-guest-signin-hint");
        await TabUntilAsync(page, opener);
        await page.Keyboard.PressAsync("Enter");

        var sheet = page.Locator(".ws-sheet[role=\"dialog\"]");
        await Expect(sheet).ToBeVisibleAsync();
        await Expect(page.Locator("#ws-title")).ToBeFocusedAsync();

        var inside = await MarkActionsAsync(page, ".ws-sheet");
        Assert.True(inside.Count >= 1, "the sheet of ways drew no way to sign in");

        // Twice round the sheet, forwards and back: the focus never leaves it (D41-F3, Tab only inside).
        foreach (var key in new[] { "Tab", "Shift+Tab" })
        {
            for (var i = 0; i < (inside.Count * 2) + 2; i++)
            {
                await page.Keyboard.PressAsync(key);
                var within = await page.EvaluateAsync<bool>(
                    "() => !!document.activeElement && !!document.activeElement.closest('.ws-sheet')");
                Assert.True(within, $"{key} #{i + 1} took the focus out of the open sheet");
            }
        }

        await page.Keyboard.PressAsync("Escape");
        await Expect(sheet).ToHaveCountAsync(0);
        await Expect(opener).ToBeFocusedAsync();
    }

    private async Task<IBrowserContext> NewGuestContextAsync(Theme theme)
    {
        var options = BrowserProfiles.ForProfile(BrowserProfile.Desktop, theme);
        options.ReducedMotion = ReducedMotion.Reduce;
        var context = await _pw.Chromium.NewContextAsync(options);
        await BrowserProfiles.ApplyPublicSurfaceThemeAsync(context, _pw.BaseUrl, theme);
        return context;
    }

    // The class is taken from the space's own schedule, never by id, so the pass follows the seed as it moves.
    private async Task OpenGuestBookingAsync(IPage page)
    {
        await page.GotoAsync($"{_pw.BaseUrl}/s/{Slug}/classes");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        var bookHref = await page.EvaluateAsync<string?>(
            "slug => { const a = document.querySelector(`a[href*=\"/s/${slug}/book/\"]`); return a ? a.getAttribute('href') : null; }",
            Slug);
        Skip.If(bookHref is null, $"/s/{Slug}/classes lists no bookable class — the demo seed did not run on this stand.");

        await page.GotoAsync(bookHref!.StartsWith("http", StringComparison.Ordinal) ? bookHref : $"{_pw.BaseUrl}{bookHref}");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await Expect(page.Locator(".bk-sheet")).ToBeVisibleAsync();
        // The sheet is interactive only once the circuit has started: the payment choice is drawn by it.
        await Expect(page.Locator(".bk-pay-ways")).ToBeVisibleAsync();
    }

    // Gives every visible action under the root a mark and returns mark → a readable name for the failure message.
    private static async Task<Dictionary<string, string>> MarkActionsAsync(IPage page, string rootSelector)
    {
        var marked = await page.EvaluateAsync<string[][]>(
            """
            ([root, selector]) => [...document.querySelectorAll(`${root} :is(${selector})`)]
                .filter(el => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0 && !el.closest('[aria-hidden="true"], [inert]'); })
                .map((el, i) => {
                    const mark = `kb-${i}`;
                    el.setAttribute('data-kb', mark);
                    const name = el.getAttribute('aria-label') || el.textContent.trim().replace(/\s+/g, ' ').slice(0, 40) || el.getAttribute('name') || el.tagName;
                    return [mark, `${el.tagName.toLowerCase()} «${name}»`];
                })
            """,
            new[] { rootSelector, ActionSelector });
        return marked.ToDictionary(m => m[0], m => m[1], StringComparer.Ordinal);
    }

    // A focus inside a control (a switch's inner input) counts for the control that carries the mark.
    private static Task<string?> FocusedMarkAsync(IPage page) =>
        page.EvaluateAsync<string?>(
            "() => { const el = document.activeElement && document.activeElement.closest('[data-kb]'); return el ? el.getAttribute('data-kb') : null; }");

    private static async Task TabUntilAsync(IPage page, ILocator target)
    {
        var presses = 0;
        while (presses < MaxTabPresses
               && !await target.EvaluateAsync<bool>("el => el === document.activeElement || el.contains(document.activeElement)"))
        {
            await page.Keyboard.PressAsync("Tab");
            presses++;
        }

        Assert.True(presses < MaxTabPresses, $"Tab did not reach {target} in {MaxTabPresses} presses");
    }
}
