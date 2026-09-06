using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #5201 — the sign-in banner must render only strings this product authored. An arm above `_ => null`
// used to echo an unrecognised `?error=` value, so text chosen by whoever composed the link appeared as
// the product's own message, in its own error styling, on the authentication surface (measured live on
// staging and on production 2026-09-06). The known-code case is the control: it proves the banner still
// renders, so an all-quiet banner cannot pass this suite by being broken outright.
public sealed class SignInErrorBannerTests : FlowOSTestContext
{
    private const string BogusCode = "zenbook_bogus_control";

    // Scoped to the banner element, not to `cut.Markup`: the page carries its own query string forward
    // into the mode-toggle link and the provider challenge URLs, so the code legitimately reappears
    // there (URL-escaped) in a place the caller already controls. Asserting over the whole markup fails
    // on that and says nothing about the banner — measured while writing this test.

    private IRenderedComponent<SignInPage> RenderWithError(string error)
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?error={error}");

        return Render<SignInPage>();
    }

    [Fact]
    public void UnrecognisedErrorCode_RendersNoBanner()
    {
        var cut = RenderWithError(BogusCode);

        Assert.Empty(cut.FindAll(".auth-error"));
    }

    [Fact]
    public void KnownErrorCode_RendersTheProductsOwnSentence()
    {
        var cut = RenderWithError("email_not_confirmed");

        var banner = cut.Find(".auth-error");
        Assert.Contains("This address has not been confirmed yet", banner.TextContent);
        Assert.DoesNotContain("email_not_confirmed", banner.TextContent);
    }

    // The register door forwards its own query here rather than rendering a banner of its own
    // (RegisterPage.razor), so a value delivered through /account/register reaches the same sink.
    [Fact]
    public void UnrecognisedErrorCode_RendersNoBanner_InRegisterMode()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost/account/sign-in?mode=register&error={BogusCode}");

        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll(".auth-error"));
    }
}
