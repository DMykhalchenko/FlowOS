using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #988: sign-in / register must render a social provider button only when that provider's credentials
// are configured (its auth scheme is registered); an unconfigured provider's button would error on click.
// Post #1518 redesign: providers live in a bottom-sheet (.auth-sheet) revealed by the "Socials" dock
// button; the email/password form is always rendered directly (no <details> disclosure).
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

    [Fact]
    public void SignIn_EmailForm_RendersDirectly_WithoutDetailsDisclosure()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        // No <details> disclosure in the redesigned screen — the email form is always visible.
        Assert.DoesNotContain("<details", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(cut.Find("input[type='email']"));
        Assert.NotNull(cut.Find("button[type='submit']"));
    }

    [Fact]
    public void SignIn_WithExternalProvider_KeepsEmailFormDirect_AndProviderInSheet()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        // Email form stays directly interactive even when an external provider exists (no disclosure).
        Assert.DoesNotContain("<details", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(cut.Find("input[type='email']"));

        // Providers are not shown until the social sheet is opened.
        Assert.DoesNotContain("Continue with Google", cut.Markup);
        OpenSocialSheet(cut);
        Assert.NotNull(cut.Find(".auth-sheet"));
        Assert.Contains("Continue with Google", cut.Markup);
    }

    private static void OpenSocialSheet(IRenderedComponent<SignInPage> cut)
        => cut.Find("button[aria-label='Socials']").Click();
}
