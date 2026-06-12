using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #988: sign-in / register must render a social provider button only when that provider's credentials
// are configured (its auth scheme is registered); an unconfigured provider's button would error on click.
public sealed class AuthProviderButtonsTests : FlowOSTestContext
{
    [Fact]
    public void SignIn_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Google"));

        var cut = Render<SignInPage>();

        Assert.Contains("Continue with Google", cut.Markup);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }

    [Fact]
    public void Register_ShowsOnlyConfiguredProviderButtons()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider("Facebook"));

        var cut = Render<RegisterPage>();

        Assert.Contains("Continue with Facebook", cut.Markup);
        Assert.DoesNotContain("Continue with Google", cut.Markup);
    }

    [Fact]
    public void SignIn_HidesAllProviderButtons_WhenNoneConfigured()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());

        var cut = Render<SignInPage>();

        Assert.DoesNotContain("Continue with Google", cut.Markup);
        Assert.DoesNotContain("Continue with Facebook", cut.Markup);
    }
}
