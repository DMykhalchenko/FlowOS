using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #988: sign-in / register must render a social provider button only when that provider's credentials
// are configured (its auth scheme is registered); an unconfigured provider's button would error on click.
// DEC-156 (#6882): the ways in are rows on the door itself (.auth-ways), not behind a dock key; the bottom
// sheet (.auth-sheet) now holds only the email/password detail, opened by the door's email row.
public sealed class AuthProviderButtonsTests : FlowOSTestContext
{
    [Fact]
    public void SignIn_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Google", cut.Find(".auth-ways").TextContent);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }

    [Fact]
    public void Register_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Facebook"));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/sign-in");

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Facebook", cut.Find(".auth-ways").TextContent);
        Assert.DoesNotContain("Continue with Google", cut.Markup);
    }

    [Fact]
    public void SignIn_HidesAConfiguredProvider_ThePlatformHasNotVerified()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google", "Facebook"));
        var availability = (FakeSignInProviderAvailability)Services.GetRequiredService<FlowOS.Web.Account.ISignInProviderAvailability>();
        availability.Withdrawn.Add(FlowOS.Modules.Platform.Domain.SignInProviders.SignInProviderKind.Facebook);

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Google", cut.Find(".auth-ways").TextContent);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }

    [Fact]
    public void SignIn_HidesAllProviderButtons_WhenNoneConfigured()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.DoesNotContain("Continue with Google", cut.Markup);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
        // The email row is not a provider and is always there, so an empty provider set is not an empty door.
        Assert.Contains("Continue with email", cut.Find(".auth-ways").TextContent);
    }

    // DEC-121 (its SMS-only ruling 2 is DEC-122's) — email+password is a RESERVE authenticator, not the door's field. DEC-156 made it a ROW on the
    // door whose tap opens the sheet on the two fields; the positive half keeps "no email field on the door"
    // from passing for a page that failed to render.
    [Fact]
    public void SignIn_EmailForm_OpensFromTheDoorsEmailRow()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("input[type='email']"));
        Assert.Empty(cut.FindAll(".auth-sheet"));
        Assert.NotNull(cut.Find("input[name=PhoneNumber]"));

        // The passkey row is driven by passkey.js and has no Blazor handler, so name the row by what it is.
        cut.FindAll(".auth-ways button.auth-prov:not([data-passkey])")
            .Single(b => b.TextContent.Contains("Continue with email")).Click();

        Assert.NotNull(cut.Find(".auth-sheet input[name=Email]"));
        Assert.NotNull(cut.Find("input[name=Password]"));
        // It posts to the sign-in endpoint, not to the door's own two-step route.
        Assert.Equal("/account/login", cut.Find("form#af-email").GetAttribute("action"));
    }

    [Fact]
    public void SignIn_WithExternalProvider_ShowsItOnTheDoor_NotInTheSheet()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Google", cut.Find(".auth-ways").TextContent);
        Assert.Empty(cut.FindAll(".auth-sheet"));
    }

    // DEC-157 — the lead passkey row, its hint and the prompt line are gone from the door: the passkey is the
    // first branch of the dock's one key, not a row.
    [Fact]
    public void SignIn_HasNoPasskeyRow_NoHint_AndNoWaysPrompt()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        // The number step: the choice screen (board Welcome) carries the passkey as its own button, the step after it does not.
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost/account/sign-in?step=phone");
        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("[data-passkey='sign-in']"));
        Assert.Empty(cut.FindAll(".auth-prov--lead"));
        Assert.Empty(cut.FindAll(".auth-ways-hint"));
        Assert.Empty(cut.FindAll(".auth-ways-prompt"));
        Assert.DoesNotContain("Registered with email", cut.Markup);
        Assert.DoesNotContain("Реєструвалися", cut.Markup);
    }

    // DEC-157/158 — the door has exactly one key, in the flow under the number and labelled «Вхід» whatever
    // channel is behind it, and it carries the hook passkey.js uses to start the ceremony where this browser
    // has a passkey.
    [Fact]
    public void SignIn_DoorHasOneKey_SignIn_MarkedForThePasskeyBranch()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        var keys = cut.FindAll("form#af .auth-submit");
        var key = Assert.Single(keys);
        Assert.Equal("Sign in", key.QuerySelector("span")!.TextContent.Trim());
        Assert.Equal("true", key.GetAttribute("data-passkey-key"));
    }

    // DEC-158 (#6913) — the soft keyboard's return key says what it does: «Go» on the number, so Enter on the
    // phone keypad is the same action as the key under it.
    [Fact]
    public void SignIn_NumberFieldAsksTheKeyboardForAGoKey()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.Equal("go", cut.Find("form#af input[name=PhoneNumber]").GetAttribute("enterkeyhint"));
    }
}
