using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Regression guards for #1330, retargeted to the unified auth screen (#1518): a validation error must
// surface without hiding or clearing the register form fields. The old <details.auth-email> disclosure
// was removed — the email/password form is always rendered directly; the error shows in .auth-error.
public sealed class RegisterFormStateTests : FlowOSTestContext
{
    public RegisterFormStateTests()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    [Fact]
    public void RegisterMode_WithError_ShowsErrorAndKeepsFormVisible()
    {
        Navigate("/account/sign-in?mode=register&error=Passwords+do+not+match.");
        var cut = Render<SignInPage>();

        var error = cut.Find(".auth-error");
        Assert.Contains("Passwords do not match.", error.TextContent);

        Assert.NotNull(cut.Find("input[name=FullName]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
    }

    [Fact]
    public void RegisterMode_WithoutError_RendersFormWithNoError()
    {
        Navigate("/account/sign-in?mode=register");
        var cut = Render<SignInPage>();

        Assert.Empty(cut.FindAll(".auth-error"));
        Assert.NotNull(cut.Find("input[name=FullName]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
    }

    [Fact]
    public void RegisterMode_WithPrefilledFields_SetsInputValues()
    {
        Navigate("/account/sign-in?mode=register&error=Passwords+do+not+match.&fullname=Daria+Koval&email=daria%40example.com");
        var cut = Render<SignInPage>();

        Assert.Equal("Daria Koval", cut.Find("input[name=FullName]").GetAttribute("value"));
        Assert.Equal("daria@example.com", cut.Find("input[name=Email]").GetAttribute("value"));
    }

    [Fact]
    public void RegisterMode_WithoutPrefilledFields_InputsHaveNoValue()
    {
        Navigate("/account/sign-in?mode=register");
        var cut = Render<SignInPage>();

        var nameVal = cut.Find("input[name=FullName]").GetAttribute("value");
        var emailVal = cut.Find("input[name=Email]").GetAttribute("value");
        Assert.True(string.IsNullOrEmpty(nameVal));
        Assert.True(string.IsNullOrEmpty(emailVal));
    }

    private void Navigate(string relativeUrl)
        => Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"http://localhost{relativeUrl}");
}
