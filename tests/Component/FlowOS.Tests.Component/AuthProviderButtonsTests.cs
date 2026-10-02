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
            .NavigateTo("http://localhost/account/sign-in?mode=register");

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Facebook", cut.Find(".auth-ways").TextContent);
        Assert.DoesNotContain("Continue with Google", cut.Markup);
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

    // DEC-121 — email+password is a RESERVE authenticator, not the door's field. DEC-156 made it a ROW on the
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

    // DEC-156 ruling 2 — the passkey row LEADS the list and is the primary one, and ruling 4's line sits
    // under it. Both ship `hidden`: only the browser can tell whether an authenticator exists.
    [Fact]
    public void SignIn_PassKeyRow_LeadsTheWays_AndIsHiddenUntilTheBrowserSaysSo()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        var first = cut.Find(".auth-ways").Children.First();
        Assert.Equal("sign-in", first.GetAttribute("data-passkey"));
        Assert.Contains("auth-prov--lead", first.ClassName);
        Assert.True(first.HasAttribute("hidden"));
        Assert.True(first.HasAttribute("data-passkey-optional"));
        Assert.Equal("Face ID", first.GetAttribute("data-label-face-id"));
        // WCAG 2.5.3 — the accessible name is the visible text, so no aria-label that could differ from it.
        Assert.False(first.HasAttribute("aria-label"));

        var hint = cut.Find(".auth-ways-hint");
        Assert.True(hint.HasAttribute("hidden"));
        Assert.True(hint.HasAttribute("data-passkey-optional"));
    }

    // DEC-156 ruling 3 — the line that says who the rows are for.
    [Fact]
    public void SignIn_ExplainsWhoTheWaysAreFor()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.NotEmpty(cut.FindAll("p.auth-ways-prompt"));
    }
}
