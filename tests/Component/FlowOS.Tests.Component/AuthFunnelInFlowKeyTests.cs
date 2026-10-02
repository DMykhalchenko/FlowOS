using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-158 (#6913) — every auth screen concludes its form with an in-flow key (AuthSubmit) and asks for a new
// password once: the eye toggle on FlowLineField shows what was typed, so a second field is friction, not safety.
public sealed class AuthFunnelInFlowKeyTests : FlowOSTestContext
{
    private IRenderedComponent<TComponent> RenderAt<TComponent>(string url) where TComponent : IComponent
    {
        Services.AddSingleton<IAuthenticationSchemeProvider>(new FakeAuthenticationSchemeProvider());
        Services.GetRequiredService<NavigationManager>().NavigateTo($"http://localhost{url}");
        return Render<TComponent>();
    }

    [Fact]
    public void ResetPassword_AsksForTheNewPasswordOnce_AndSubmitsFromInsideTheForm()
    {
        var cut = RenderAt<ResetPasswordPage>("/account/reset-password?Email=a%40b.co&Token=tok");

        Assert.Single(cut.FindAll("form#rpf input[type=password]"));
        Assert.Empty(cut.FindAll("input[name=ConfirmPassword]"));
        Assert.Single(cut.FindAll("form#rpf .auth-submit"));
        Assert.Empty(cut.FindAll(".auth-dock"));
    }

    [Fact]
    public void SecureYourAccount_AsksForTheNewPasswordOnce_AndContinuesFromTheFlow()
    {
        var cut = RenderAt<SecureYourAccountPage>("/account/secure-your-account");

        Assert.Single(cut.FindAll("form.secure-pw input[type=password]"));
        Assert.Empty(cut.FindAll("input[name=ConfirmPassword]"));
        Assert.Single(cut.FindAll("a.auth-submit"));
        Assert.Empty(cut.FindAll(".auth-dock"));
    }

    [Theory]
    [InlineData("/account/forgot-password", "form#fpf")]
    [InlineData("/account/forgot-password?method=phone", "form#fpf")]
    public void ForgotPassword_EveryStep_HasItsKeyInsideItsForm(string url, string form)
    {
        var cut = RenderAt<ForgotPasswordPage>(url);

        Assert.Single(cut.FindAll($"{form} .auth-submit"));
        Assert.Empty(cut.FindAll(".auth-dock"));
    }
}
