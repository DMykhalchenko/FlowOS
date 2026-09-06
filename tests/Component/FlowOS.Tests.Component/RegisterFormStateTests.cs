using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components.Pages.Account;
using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Regression guards for #1330, retargeted to the unified auth screen (#1518): a validation error must
// surface without hiding or clearing the register form fields. The old <details.auth-email> disclosure
// was removed — the email/password form is always rendered directly; the error shows in .auth-error.
//
// #5201 retargeted the fixture from the message TEXT to its code: the register POST used to send the
// sentence itself in `?error=`, which only rendered because the banner echoed any unrecognised value.
// The motive of these tests is unchanged and is the reason they were adapted rather than deleted — an
// error must still SURFACE, and must not hide or clear the form.
public sealed class RegisterFormStateTests : FlowOSTestContext
{
    public RegisterFormStateTests()
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
    }

    [Fact]
    public void RegisterMode_WithError_ShowsErrorAndKeepsFormVisible()
    {
        Navigate("/account/sign-in?mode=register&error=password_mismatch");
        var cut = Render<SignInPage>();

        var error = cut.Find(".auth-error");
        Assert.Contains("The two passwords do not match.", error.TextContent);

        Assert.NotNull(cut.Find("input[name=FullName]"));
        Assert.NotNull(cut.Find("input[name=Email]"));
    }

    // #5205 review — display_name is character varying(200) NOT NULL, and nothing between this public
    // form and that column checked it: a longer name died as a DbUpdateException, i.e. a 500 on an
    // unauthenticated door. The attribute stops a browser; AccountEndpoints stops everything else.
    [Fact]
    public void RegisterMode_BoundsTheNameToTheColumnWidth()
    {
        Navigate("/account/sign-in?mode=register");
        var cut = Render<SignInPage>();

        Assert.Equal(
            ProfileDisplayName.MaxLength.ToString(CultureInfo.InvariantCulture),
            cut.Find("input[name=FullName]").GetAttribute("maxlength"));
    }

    [Fact]
    public void RegisterMode_RendersTheTooLongRefusal_AsThePagesOwnSentence()
    {
        Navigate("/account/sign-in?mode=register&error=display_name_too_long");
        var cut = Render<SignInPage>();

        var error = cut.Find(".auth-error");
        Assert.Contains("too long", error.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("display_name_too_long", error.TextContent);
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
        Navigate("/account/sign-in?mode=register&error=password_mismatch&fullname=Daria+Koval&email=daria%40example.com");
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
