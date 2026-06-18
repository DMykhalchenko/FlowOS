using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Regression guards for #1330: validation error must not collapse the email disclosure or clear fields.
public sealed class RegisterFormStateTests : FlowOSTestContext
{
    public RegisterFormStateTests()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    [Fact]
    public void RegisterPage_WithError_OpensEmailDisclosure()
    {
        Navigate("/account/register?error=Passwords+do+not+match.");
        var cut = Render<RegisterPage>();

        var details = cut.Find("details.auth-email");
        Assert.NotNull(details.GetAttribute("open"));
    }

    [Fact]
    public void RegisterPage_WithoutError_DoesNotForceOpenDisclosure()
    {
        Navigate("/account/register");
        var cut = Render<RegisterPage>();

        var details = cut.Find("details.auth-email");
        Assert.Null(details.GetAttribute("open"));
    }

    [Fact]
    public void RegisterPage_WithPrefilledFields_SetsInputValues()
    {
        Navigate("/account/register?error=Passwords+do+not+match.&fullname=Daria+Koval&email=daria%40example.com");
        var cut = Render<RegisterPage>();

        Assert.Equal("Daria Koval", cut.Find("input[name=FullName]").GetAttribute("value"));
        Assert.Equal("daria@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    [Fact]
    public void RegisterPage_WithoutPrefilledFields_InputsHaveNoValue()
    {
        Navigate("/account/register");
        var cut = Render<RegisterPage>();

        var nameVal = cut.Find("input[name=FullName]").GetAttribute("value");
        var emailVal = cut.Find("input[name=Email]").GetAttribute("value");
        Assert.True(string.IsNullOrEmpty(nameVal));
        Assert.True(string.IsNullOrEmpty(emailVal));
    }

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
