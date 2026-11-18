using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Regression guards for #1330, retargeted twice: to the unified auth screen (#1518), and now to the ONE
// door (#5236 / DEC-121 (its SMS-only ruling 2 is DEC-122's)). The motive has never changed and is why these were adapted rather than
// deleted — **an error must SURFACE, and must not hide or clear what was typed.** What changed under it
// is the form: there is no register mode and no name/email/password on the door any more, so the field
// whose value must survive a refusal is the phone number.
//
// #5201 retargeted the fixture from the message TEXT to its code: the POST used to send the sentence
// itself in `?error=`, which only rendered because the banner echoed any unrecognised value.
public sealed class RegisterFormStateTests : FlowOSTestContext
{
    public RegisterFormStateTests()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    [Fact]
    public void WithError_ShowsErrorAndKeepsTheFieldVisible()
    {
        Navigate("/account/sign-in?error=phone_number_invalid");
        var cut = Render<SignInPage>();

        var error = cut.Find(".auth-error");
        Assert.Contains("phone", error.TextContent, StringComparison.OrdinalIgnoreCase);

        Assert.NotNull(cut.Find("input[name=PhoneNumber]"));
    }

    // DEC-121 — the door asks for the number and nothing else. Asserted as an ABSENCE with its positive
    // half in the same test: the phone field must be there, or "no email field" would pass for a page
    // that failed to render at all.
    [Fact]
    public void TheDoor_AsksForTheNumberAndNothingElse()
    {
        Navigate("/account/sign-in");
        var cut = Render<SignInPage>();

        Assert.Single(cut.FindAll("input[name=PhoneNumber]"));
        Assert.Empty(cut.FindAll("input[name=Email]"));
        Assert.Empty(cut.FindAll("input[name=Password]"));
        Assert.Empty(cut.FindAll("input[name=FullName]"));
        Assert.Empty(cut.FindAll("input[name=ConfirmPassword]"));
    }

    // The switch is gone because there is nothing left to switch between: the number decides whether an
    // attempt ends in a sign-in or a registration, and it decides it after the code.
    [Fact]
    public void TheDoor_OffersNoSignInRegisterToggle()
    {
        Navigate("/account/sign-in?step=phone");
        var cut = Render<SignInPage>();

        // DEC-158 — one key, in the flow under the number (the number step, ?step=phone: the phone's choice screen has its own
        // two keys, SignInChoiceScreenTests); the page renders no dock at all. The ways in are
        // rows on the door, and the email sheet closes by swipe / scrim / Escape (§4d), never a dock key.
        Assert.Empty(cut.FindAll(".auth-dock"));
        Assert.Single(cut.FindAll(".auth-submit"));
    }

    [Fact]
    public void WhileTheEmailSheetIsUp_TheSheetHoldsItsOwnConfirmKeyAndHasNoCloseKey()
    {
        Navigate("/account/sign-in?error=phone_held_by_another_sign_in");
        var cut = Render<SignInPage>();

        // §4d (#6831): a sheet has no «Закрити» key — it closes by swipe, the scrim and Escape. DEC-158: its
        // confirm key is inside the sheet's form, under the password, so it needs no dock lifted over the scrim.
        Assert.Empty(cut.FindAll(".auth-dock"));
        Assert.NotNull(cut.Find(".auth-scrim"));
        Assert.Single(cut.FindAll("form#af-email .auth-submit"));
    }

    [Fact]
    public void WithoutError_RendersTheFormWithNoError()
    {
        Navigate("/account/sign-in");
        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll(".auth-error"));
        Assert.NotNull(cut.Find("input[name=PhoneNumber]"));
    }

    // A refusal must come back with the number still in the field — retyping it is the one thing this
    // door can make someone do twice.
    [Fact]
    public void WithAPrefilledNumber_SetsTheInputValue()
    {
        Navigate("/account/sign-in?error=phone_number_invalid&phone=%2B380681234567");
        var cut = Render<SignInPage>();

        Assert.Equal("+380681234567", cut.Find("input[name=PhoneNumber]").GetAttribute("value"));
    }

    [Fact]
    public void WithoutAPrefilledNumber_TheInputHasNoValue()
    {
        Navigate("/account/sign-in");
        var cut = Render<SignInPage>();

        Assert.True(string.IsNullOrEmpty(cut.Find("input[name=PhoneNumber]").GetAttribute("value")));
    }

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
