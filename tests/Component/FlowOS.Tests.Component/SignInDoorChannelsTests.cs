using System.Linq;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// DEC-152 — the THIRD reversal of this question (DEC-121 SMS-only → DEC-122 Telegram-primary → this).
// The door now leads with SMS wherever ISmsChannelAvailability.IsConfigured, and falls back to Telegram
// symmetrically (DEC-152 ruling 2, mirroring DEC-122 ruling 7's own reasoning) where it is not. Both
// halves are asserted here for the same reason DEC-122's suite asserted both of its own: a door with
// only the SMS branch is the #5284 outage this reversal must not re-create if a stand ever has no SMS
// credential, and a door that silently keeps Telegram primary regardless of configuration would not be
// this decision at all.
//
// The controls are what make these tests evidence rather than shape-matching. Each assertion of
// PRESENCE is paired with an assertion that the same instrument reports ABSENCE on the code step or in
// the opposite configuration, so a query that matched everything, or a page that rendered nothing,
// cannot pass this suite.
public sealed class SignInDoorChannelsTests : FlowOSTestContext
{
    private IRenderedComponent<SignInPage> RenderDoor(string query = "", bool smsConfigured = true)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        // Registered AFTER the base context's default so this one wins. `true` is the default because
        // it is this decision's own default channel.
        Services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability>(
            new FakeSmsChannelAvailability(smsConfigured));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in{query}");

        return Render<SignInPage>();
    }

    // DEC-152 ruling 1. Asserted on the FORM's action rather than on the label, because the label is
    // what a person reads and the action is what actually happens — #5284 was a door whose key looked
    // right and reached a channel that could not work.
    [Fact]
    public void TheConfirmKeyTakesTheSmsBranchWhenConfigured()
    {
        var cut = RenderDoor();

        var form = cut.Find("form#af");
        Assert.Equal("/account/sign-in/phone", form.GetAttribute("action"));

        // The lit key submits THAT form, not some other one — the two are separable and were.
        var confirm = cut.Find(".adk-confirm");
        Assert.Equal("af", confirm.GetAttribute("form"));
        // Exact text, not Contains: "SMS" alone is the whole label, matching the one-word precedent
        // DEC-122 set for "Telegram" (#5618).
        Assert.Equal("SMS", confirm.QuerySelector("span")!.TextContent.Trim());
    }

    // DEC-152 ruling 2 — the symmetric application of DEC-122 ruling 7's own reasoning to the
    // newly-primary channel: where SMS cannot be sent, the door must not render a lit key that can
    // only answer `otp_unavailable`, so Telegram auto-surfaces as the sole primary branch instead.
    // This is the exact pre-DEC-152 shape, reached from the opposite configuration.
    [Fact]
    public void TheConfirmKeyFallsBackToTelegramWhenSmsIsNotConfigured()
    {
        var cut = RenderDoor(smsConfigured: false);

        var form = cut.Find("form#af");
        Assert.Equal("/account/telegram-signin/start", form.GetAttribute("action"));

        var confirm = cut.Find(".adk-confirm");
        Assert.Equal("af", confirm.GetAttribute("form"));
        Assert.Equal("Telegram", confirm.QuerySelector("span")!.TextContent.Trim());

        // And the door still has exactly one branch — the fallback must not leave the primary key
        // pointed at SMS while showing a Telegram label, or vice versa.
        Assert.DoesNotContain("SendSmsInstead", cut.Markup);
    }

    // DEC-152 ruling 1 — Telegram is a reserve authenticator now, reachable from the sheet rather than
    // beside the field. Same `formaction` mechanism DEC-122 ruling 2 used for the (now-removed) SMS
    // alt-link, applied to Telegram from inside the sheet instead.
    [Fact]
    public void TelegramSheetRowIsOfferedWhenSmsIsThePrimaryBranch()
    {
        var cut = RenderDoor();
        OpenSocialSheet(cut);

        var telegramRow = cut.FindAll(".auth-sheet button.auth-prov")
            .Single(b => b.GetAttribute("formaction") == "/account/telegram-signin/start");

        Assert.Equal("af", telegramRow.GetAttribute("form"));
        Assert.Contains("Telegram", telegramRow.TextContent);
    }

    // The row must not offer the SAME destination the door's own primary key already posts to — that
    // would be a redundant entry, not a second, distinct way in.
    [Fact]
    public void TelegramSheetRowIsAbsentWhenTelegramIsAlreadyThePrimaryBranch()
    {
        var cut = RenderDoor(smsConfigured: false);
        OpenSocialSheet(cut);

        Assert.Empty(cut.FindAll(".auth-sheet button[formaction='/account/telegram-signin/start']"));
    }

    // The control for the sheet-row tests above: canon drops the reserve sheet's own toggle key on the
    // code step (a code is in flight, and opening it would abandon the attempt silently), so neither
    // configuration renders a way to open the sheet at all there.
    [Fact]
    public void TheCodeStepOffersNoChannelChoice()
    {
        var cut = RenderDoor("?phase=code&phone=%2B380501234567");

        Assert.Empty(cut.FindAll("button[aria-label='Other ways']"));
        Assert.Equal("/account/sign-in/phone/confirm", cut.Find("form#af").GetAttribute("action"));
    }

    // Enter, and the phone keypad's Go key, must land on the branch the lit key names — whichever one
    // FormAction currently answers. They submit a form's FIRST submit button in tree order, so without
    // a default button owning implicit submission the keyboard could silently diverge from the lit key
    // if a later control ever carries its own `formaction`.
    [Fact]
    public void ImplicitSubmissionLandsOnThePrimaryBranch()
    {
        var cut = RenderDoor();

        var submits = cut.FindAll("form#af button[type=submit], form#af button:not([type])");
        Assert.NotEmpty(submits);

        var first = submits[0];
        Assert.Contains("auth-default-submit", first.ClassName ?? string.Empty);
        // It must NOT override the form's action, or Enter would leave the primary branch.
        Assert.False(first.HasAttribute("formaction"));
    }

    private static void OpenSocialSheet(IRenderedComponent<SignInPage> cut)
        => cut.Find("button[aria-label='Other ways']").Click();
}
