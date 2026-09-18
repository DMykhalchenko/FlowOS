using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #988: sign-in / register must render a social provider button only when that provider's credentials
// are configured (its auth scheme is registered); an unconfigured provider's button would error on click.
// Post #1518 redesign: providers live in a bottom-sheet (.auth-sheet) revealed by the "Other ways" dock
// button (renamed from "Socials" by #5618 — the sheet also holds email/password and the passkey row,
// neither a social network); the email/password form is always rendered directly (no <details> disclosure).
public sealed class AuthProviderButtonsTests : FlowOSTestContext
{
    [Fact]
    public void SignIn_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();
        OpenSocialSheet(cut);

        Assert.Contains("Continue with Google", cut.Markup);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }

    [Fact]
    public void Register_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Facebook"));

        Services.GetRequiredService<NavigationManager>()
            .NavigateTo("http://localhost/account/sign-in?mode=register");

        var cut = Render<SignInPage>();
        OpenSocialSheet(cut);

        Assert.Contains("Continue with Facebook", cut.Markup);
        Assert.DoesNotContain("Continue with Google", cut.Markup);
    }

    [Fact]
    public void SignIn_HidesAllProviderButtons_WhenNoneConfigured()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();
        OpenSocialSheet(cut);

        Assert.DoesNotContain("Continue with Google", cut.Markup);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }

    // DEC-121 — email+password is a RESERVE authenticator and lives in the sheet beside Google and Meta,
    // not on the door. It was rendered directly here until #5236; the assertion is inverted for the same
    // reason the door changed, and keeps its positive half so "no email field" cannot pass for a page
    // that failed to render.
    [Fact]
    public void SignIn_EmailForm_LivesInTheSheet_NotOnTheDoor()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll("input[type='email']"));
        Assert.NotNull(cut.Find("input[name=PhoneNumber]"));

        OpenSocialSheet(cut);
        // #5325 — `:not([data-passkey])`, because the sheet's FIRST row is now «увійти ключем доступу» and this
        // selector was positional. A passkey row carries no Blazor handler (it is driven by passkey.js),
        // so the positional form failed with «the element does not have an event handler for onclick» —
        // a message about the wrong element entirely. Name the row by what it is.
        cut.Find(".auth-sheet button.auth-prov:not([data-passkey])").Click();

        Assert.NotNull(cut.Find("input[name=Email]"));
        Assert.NotNull(cut.Find("input[name=Password]"));
        // It posts to the sign-in endpoint, not to the door's own two-step route.
        Assert.Equal("/account/login", cut.Find("form#af-email").GetAttribute("action"));
    }

    [Fact]
    public void SignIn_WithExternalProvider_ShowsItOnlyInsideTheSheet()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        // Providers are not shown until the sheet is opened.
        Assert.DoesNotContain("Continue with Google", cut.Markup);
        OpenSocialSheet(cut);
        Assert.NotNull(cut.Find(".auth-sheet"));
        Assert.Contains("Continue with Google", cut.Markup);
    }

    private static void OpenSocialSheet(IRenderedComponent<SignInPage> cut)
        => cut.Find("button[aria-label='Other ways']").Click();
}
