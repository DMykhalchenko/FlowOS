using System.Linq;
using FlowOS.BuildingBlocks.Application.Releases;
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
    private IRenderedComponent<SignInPage> RenderDoor(string query = "", bool smsConfigured = true, bool telegramSignInOn = true)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        // Registered AFTER the base context's default so this one wins. `true` is the default because
        // it is this decision's own default channel.
        Services.AddSingleton<FlowOS.Modules.Platform.Application.Identity.ISmsChannelAvailability>(
            new FakeSmsChannelAvailability(smsConfigured));

        Services.AddSingleton<IReleaseFlagGate>(
            telegramSignInOn ? new OnlyReleaseFlagGate(ReleaseFlags.AccountTelegramSignIn) : new OffReleaseFlagGate());

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in{query}");

        return Render<SignInPage>();
    }

    // DEC-152 ruling 1. Asserted on the FORM's action rather than on the label, because the label is
    // what a person reads and the action is what actually happens — #5284 was a door whose key looked
    // right and reached a channel that could not work.
    // #7319 3a-1 — the «E-mail» row of the sheet over a public page names its way: the e-mail sheet is already open
    // when the door arrives with `?method=email`. The sibling test below is its control: without the query it is closed.
    [Fact]
    public void TheCodeStep_OffersResendThroughItsOwnForm()
    {
        var cut = RenderDoor("?phase=code&phone=%2B380671234567");

        var form = cut.Find("form#auth-resend");
        Assert.Equal("/account/sign-in/phone/resend", form.GetAttribute("action"));
        Assert.Null(cut.Find("form#auth-resend button").GetAttribute("disabled"));
        Assert.Equal("/account/sign-in/phone/confirm", cut.Find("form#af").GetAttribute("action"));
    }

    [Fact]
    public void TheNumberStep_HasNoResend() => Assert.Empty(RenderDoor().FindAll("#auth-resend"));

    [Theory]
    [InlineData(0, 60)]
    [InlineData(10, 50)]
    [InlineData(59, 1)]
    [InlineData(60, 0)]
    [InlineData(500, 0)]
    public void TheResendWaitIsTheCookiesSixtySecondsMinusTheAgeOfTheSend(int ageSeconds, int expectedLeft)
    {
        var sent = new DateTimeOffset(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
        var pending = new FlowOS.Web.Account.PendingRegistration("+380671234567", null, null, sent);

        Assert.Equal(expectedLeft, pending.SecondsUntilResend(sent.AddSeconds(ageSeconds)));
    }

    [Fact]
    public void ACookieWithoutASendTime_MayResendAtOnce() =>
        Assert.Equal(0, new FlowOS.Web.Account.PendingRegistration("+380671234567", null, null).SecondsUntilResend(DateTimeOffset.UnixEpoch));

    [Fact]
    public void MethodEmail_OpensTheEmailSheet()
    {
        var cut = RenderDoor("?method=email&returnUrl=%2Fs%2Fdemo");

        Assert.NotEmpty(cut.FindAll(".auth-view--sheet"));
    }

    [Fact]
    public void WithoutAMethod_TheEmailSheetStaysClosed()
    {
        var cut = RenderDoor("?returnUrl=%2Fs%2Fdemo");

        Assert.Empty(cut.FindAll(".auth-view--sheet"));
        Assert.NotEmpty(cut.FindAll("[data-way=email]"));
    }

    [Fact]
    public void TheConfirmKeyTakesTheSmsBranchWhenConfigured()
    {
        var cut = RenderDoor();

        var form = cut.Find("form#af");
        Assert.Equal("/account/sign-in/phone", form.GetAttribute("action"));

        // DEC-158 — the key sits IN that form, under the number, so it submits THAT form and no other.
        var confirm = cut.Find("form#af .auth-submit");
        // DEC-157 — the key is «Вхід» whatever channel is behind it; the channel is the FORM's action.
        Assert.Equal("Sign in", confirm.QuerySelector("span")!.TextContent.Trim());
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

        var confirm = cut.Find("form#af .auth-submit");
        Assert.Equal("Sign in", confirm.QuerySelector("span")!.TextContent.Trim());

        // And the door still has exactly one branch — the fallback must not leave the primary key
        // pointed at SMS while showing a Telegram label, or vice versa.
        Assert.DoesNotContain("SendSmsInstead", cut.Markup);
    }

    // DEC-152 ruling 1 — Telegram is a reserve authenticator, a row beside the others (on the door itself
    // since DEC-156). Same `formaction` mechanism DEC-122 ruling 2 used for the (now-removed) SMS alt-link.
    [Fact]
    public void TelegramRowIsOfferedWhenSmsIsThePrimaryBranch()
    {
        var cut = RenderDoor();

        var telegramRow = cut.FindAll(".auth-ways button.auth-prov")
            .Single(b => b.GetAttribute("formaction") == "/account/telegram-signin/start");

        Assert.Equal("af", telegramRow.GetAttribute("form"));
        Assert.Contains("Telegram", telegramRow.TextContent);
        // The number field is `required` and Telegram ignores the number, so an empty field must not block it.
        Assert.True(telegramRow.HasAttribute("formnovalidate"));
    }

    // #9152 — the bot is not needed, so the row is hidden behind the flag the way a way the host has not configured is (D52-S5). Its control is the test above:
    // with the flag on the same door, the same SMS configuration, offers the row.
    [Fact]
    public void TelegramRowIsAbsentWhenTheSignInFlagIsOff()
    {
        var cut = RenderDoor(telegramSignInOn: false);

        Assert.Empty(cut.FindAll(".auth-ways button[formaction='/account/telegram-signin/start']"));
    }

    // DEC-321 — a Telegram the platform has not verified has no row; the control is the test above the flag one (same door, verified: the row is there).
    [Fact]
    public void TelegramRowIsAbsentWhenThePlatformHasNotVerifiedTelegram()
    {
        Services.AddSingleton<FlowOS.Web.Account.ISignInProviderAvailability>(new FakeSignInProviderAvailability
        {
            Withdrawn = { FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderKind.Telegram },
        });

        var cut = RenderDoor();

        Assert.Empty(cut.FindAll(".auth-ways button[formaction='/account/telegram-signin/start']"));
    }

    // The row must not offer the SAME destination the door's own primary key already posts to — that
    // would be a redundant entry, not a second, distinct way in.
    [Fact]
    public void TelegramRowIsAbsentWhenTelegramIsAlreadyThePrimaryBranch()
    {
        var cut = RenderDoor(smsConfigured: false);

        Assert.Empty(cut.FindAll(".auth-ways button[formaction='/account/telegram-signin/start']"));
    }

    // The control for the row tests above: a code is in flight on this step, and a way out sideways would
    // abandon the attempt silently, so neither configuration renders the ways in at all there.
    [Fact]
    public void TheCodeStepOffersNoChannelChoice()
    {
        var cut = RenderDoor("?phase=code&phone=%2B380501234567");

        Assert.Empty(cut.FindAll(".auth-ways"));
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
}
