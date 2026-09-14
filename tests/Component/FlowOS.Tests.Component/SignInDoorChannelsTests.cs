using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5289 / DEC-122 — the door leads with Telegram and offers SMS as a visible choice. Both halves are
// asserted here because each one alone passes for the defect the other names: a door with only the
// Telegram branch is #5284 inverted (the person without Telegram is stuck), and a door with only SMS
// IS #5284 (no stand has ever held a TurboSMS credential, so the single channel refused and took the
// only door with it).
//
// The controls are what make these tests evidence rather than shape-matching. Each assertion of
// PRESENCE is paired with an assertion that the same instrument reports ABSENCE on the code step,
// where canon says neither control belongs — so a query that matched everything, or a page that
// rendered nothing, cannot pass this suite.
public sealed class SignInDoorChannelsTests : FlowOSTestContext
{
    private IRenderedComponent<SignInPage> RenderDoor(string query = "", bool smsConfigured = true)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        // Registered AFTER the base context's default so this one wins. `true` is the default because
        // every assertion written before #5355 was written in the world where a credential exists.
        Services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability>(
            new FakeSmsChannelAvailability(smsConfigured));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in{query}");

        return Render<SignInPage>();
    }

    // DEC-122 ruling 1. Asserted on the FORM's action rather than on the label, because the label is
    // what a person reads and the action is what actually happens — #5284 was a door whose key looked
    // right and reached a channel that could not work.
    [Fact]
    public void TheConfirmKeyTakesTheTelegramBranch()
    {
        var cut = RenderDoor();

        var form = cut.Find("form#af");
        Assert.Equal("/account/telegram-signin/start", form.GetAttribute("action"));

        // The lit key submits THAT form, not some other one — the two are separable and were.
        var confirm = cut.Find(".adk-confirm");
        Assert.Equal("af", confirm.GetAttribute("form"));
        // #5618 — exact text, not Contains: "Telegram" alone (shortened from "Confirm in Telegram")
        // is the whole label now, and Contains passed identically before and after that change,
        // giving no regression protection against the label growing back.
        Assert.Equal("Telegram", confirm.QuerySelector("span")!.TextContent.Trim());
    }

    // DEC-122 ruling 2 — present on FIRST PAINT, which is what this renders: no error, no prior
    // failure, no query at all. A control revealed only after a refusal would pass a test that
    // rendered `?error=otp_send_failed` and fail this one. Since #5355 this is also the CONFIGURED
    // half of ruling 7's pair — see TheSmsAlternativeIsAbsentWhenNoSmsChannelIsConfigured below.
    [Fact]
    public void TheSmsAlternativeIsOfferedOnFirstPaint()
    {
        var cut = RenderDoor();

        var sms = cut.Find(".auth-alt button");
        Assert.Equal("/account/sign-in/phone", sms.GetAttribute("formaction"));
        Assert.Contains("SMS", sms.TextContent);
    }

    // DEC-122 ruling 7 (#5355) — the alternative is absent where no SMS can be sent. Its control is
    // TheSmsAlternativeIsOfferedOnFirstPaint above: same page, same first paint, same query, and the
    // ONLY difference is the configuration, so this cannot pass because the page failed to render or
    // because the selector matches nothing anywhere.
    [Fact]
    public void TheSmsAlternativeIsAbsentWhenNoSmsChannelIsConfigured()
    {
        var cut = RenderDoor(smsConfigured: false);

        Assert.Empty(cut.FindAll(".auth-alt"));

        // And the door still HAS a branch. Hiding the alternative must not leave a screen with no way
        // through — the DEC-122 outage was exactly a door whose only channel could not work, and a
        // gate that removed the last one would re-create it with the cue taken away.
        Assert.Equal("/account/telegram-signin/start", cut.Find("form#af").GetAttribute("action"));
    }

    // The control for both tests above. On the code step canon drops the channel choice entirely — the
    // code is already in flight and there is nothing left to choose — so the same two queries must come
    // back empty. Without this, a selector that matched any button anywhere would satisfy both.
    [Fact]
    public void TheCodeStepOffersNeitherChannelChoice()
    {
        var cut = RenderDoor("?phase=code&phone=%2B380501234567");

        Assert.Empty(cut.FindAll(".auth-alt"));
        Assert.Equal("/account/sign-in/phone/confirm", cut.Find("form#af").GetAttribute("action"));
    }

    // Enter, and the phone keypad's Go key, must land on the branch the lit key names. They submit a
    // form's FIRST submit button in tree order, and the SMS alternative sits inside the form while the
    // confirm key sits in the dock rendered after it — so without a default button owning implicit
    // submission the keyboard silently takes the secondary branch. Ordering is the whole assertion.
    [Fact]
    public void ImplicitSubmissionLandsOnTheTelegramBranch()
    {
        var cut = RenderDoor();

        var submits = cut.FindAll("form#af button[type=submit], form#af button:not([type])");
        Assert.NotEmpty(submits);

        var first = submits[0];
        Assert.Contains("auth-default-submit", first.ClassName ?? string.Empty);
        // It must NOT override the form's action, or Enter would leave the Telegram branch again.
        Assert.False(first.HasAttribute("formaction"));
    }
}
